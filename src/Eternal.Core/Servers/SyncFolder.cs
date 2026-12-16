using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using Eternal.Core.Logging;
using Eternal.Core.Persistence;
using SharpCompress.Compressors.BZip2;
using SharpCompress.Compressors.ZStandard;

namespace Eternal.Core.Servers;

public enum SyncChoice { Ask, Install, Standard }

public sealed record SyncPlan(IReadOnlyList<SyncFile> Missing, int Total)
{
    public bool Ready => Missing.Count == 0;
    public long Bytes { get; } = Missing.Sum(f => f.Bytes);
    public long Size { get; } = Missing.Sum(f => f.Size);
}

public sealed class SyncedFile
{
    public long Size { get; set; }
    public long Modified { get; set; }
    public string Sha256 { get; set; } = "";
    // Servers it was installed for. Empty if the game already had it.
    public string[] For { get; set; } = [];
}

public sealed class SyncStateData
{
    public ConcurrentDictionary<string, SyncChoice> Choices { get; set; } = [];
    public ConcurrentDictionary<string, SyncedFile> Files { get; set; } = [];
}

[JsonSourceGenerationOptions(RespectNullableAnnotations = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(SyncStateData))]
internal sealed partial class SyncStateJson : JsonSerializerContext;

// Files go to the game's own "download" folder. Their hashes are kept in stateFile, since reading 4 GB on every join
// takes too long on a hard drive.
public sealed class SyncFolder(string stateFile, string modDir)
{
    private const string Folder = "download";
    private const int BigFile = 1024 * 1024;
    private const int BigAtOnce = 12;
    private const int SmallAtOnce = 24;
    private const int Tries = 3;

    private readonly SyncStateData _state = JsonFile.Load(stateFile, SyncStateJson.Default.SyncStateData, () => new SyncStateData(), out _);
    private readonly object _saving = new();

    internal TimeSpan StallLimit { get; init; } = TimeSpan.FromSeconds(30);
    internal TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);

    public string ModDir => modDir;

    private string Staging => Path.Combine(modDir, Folder, ".eternal-sync");

    public SyncChoice ChoiceFor(Uri address) => _state.Choices.GetValueOrDefault(Key(address));

    public void Remember(Uri address, SyncChoice choice)
    {
        if (choice == SyncChoice.Ask)
            _state.Choices.TryRemove(Key(address), out _);
        else
            _state.Choices[Key(address)] = choice;
        Save();
    }

    public bool HasInstalled(Uri address) => _state.Files.Values.Any(f => f.For.Contains(Key(address)));

    public async Task<SyncPlan> CheckAsync(SyncList list, bool readAll, IProgress<long>? read, CancellationToken cancellation)
    {
        var missing = new ConcurrentBag<SyncFile>();
        await Parallel.ForEachAsync(list.Files, new ParallelOptions { MaxDegreeOfParallelism = 4, CancellationToken = cancellation }, async (file, token) =>
        {
            // The mod folder comes before "download" in the game's search path.
            if (!await MatchesAsync(file, file.Path, readAll, token).ConfigureAwait(false)
                && !await MatchesAsync(file, $"{Folder}/{file.Path}", readAll, token).ConfigureAwait(false))
                missing.Add(file);
            read?.Report(file.Size);
        }).ConfigureAwait(false);
        Save();
        return new SyncPlan([.. missing.OrderByDescending(f => f.Bytes)], list.Files.Count);
    }

    private async Task<bool> MatchesAsync(SyncFile file, string place, bool readAll, CancellationToken cancellation)
    {
        var info = new FileInfo(Path.Combine(modDir, place));
        if (!info.Exists || info.Length != file.Size)
            return false;
        var known = _state.Files.GetValueOrDefault(place);
        if (readAll || known is null || known.Size != info.Length || known.Modified != info.LastWriteTimeUtc.Ticks)
        {
            string hash;
            try
            {
                await using var stream = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.SequentialScan | FileOptions.Asynchronous);
                hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellation).ConfigureAwait(false));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Log.Warn($"Eternal Sync couldn't read {place}: {e.Message}");
                return false;
            }
            known = new SyncedFile { Size = info.Length, Modified = info.LastWriteTimeUtc.Ticks, Sha256 = hash, For = known?.For ?? [] };
            _state.Files[place] = known;
        }
        return known.Sha256 == file.Sha256;
    }

    public long FreeSpace() => new DriveInfo(Path.GetFullPath(modDir)).AvailableFreeSpace;

    // Returns how many files failed. Small files get their own lane, where the round trip costs more than the bytes.
    public async Task<int> InstallAsync(HttpClient http, Uri address, SyncPlan plan, IProgress<long>? progress, IProgress<int>? finished, CancellationToken cancellation)
    {
        var failed = 0;
        DeleteStaging();
        Directory.CreateDirectory(Staging);
        try
        {
            Task Lane(IEnumerable<SyncFile> files, int atOnce) => Parallel.ForEachAsync(files,
                new ParallelOptions { MaxDegreeOfParallelism = atOnce, CancellationToken = cancellation },
                async (file, token) =>
                {
                    try
                    {
                        await InstallOneAsync(http, address, file, progress, token).ConfigureAwait(false);
                        finished?.Report(1);
                    }
                    catch (Exception e) when (!token.IsCancellationRequested)
                    {
                        Log.Warn($"Eternal Sync {file.Path}: {e.Message}");
                        Interlocked.Increment(ref failed);
                    }
                });

            // Biggest first, so the last minute isn't one large map on a single connection.
            await Task.WhenAll(
                Lane(plan.Missing.Where(f => f.Bytes >= BigFile).OrderByDescending(f => f.Bytes), BigAtOnce),
                Lane(plan.Missing.Where(f => f.Bytes < BigFile), SmallAtOnce)).ConfigureAwait(false);
        }
        finally
        {
            Save();
            DeleteStaging();
        }
        return failed;
    }

    private async Task InstallOneAsync(HttpClient http, Uri address, SyncFile file, IProgress<long>? progress, CancellationToken cancellation)
    {
        for (var attempt = 1; ; attempt++)
        {
            long arrived = 0;
            try
            {
                await FetchAsync(http, address, file, n => { arrived += n; progress?.Report(n); }, cancellation).ConfigureAwait(false);
                return;
            }
            catch (Exception e) when (attempt < Tries && !cancellation.IsCancellationRequested && IsTemporary(e))
            {
                progress?.Report(-arrived);
                await Task.Delay(RetryDelay * attempt, cancellation).ConfigureAwait(false);
            }
        }
    }

    private static bool IsTemporary(Exception e) => e switch
    {
        HttpRequestException { StatusCode: { } code } => code is HttpStatusCode.TooManyRequests or HttpStatusCode.RequestTimeout || (int)code >= 500,
        HttpRequestException or HttpIOException or TimeoutException => true,
        _ => false,
    };

    private async Task FetchAsync(HttpClient http, Uri address, SyncFile file, Action<long> arrived, CancellationToken cancellation)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        stall.CancelAfter(StallLimit);
        var part = Path.Combine(Staging, Guid.NewGuid().ToString("N"));
        try
        {
            using var response = await http.GetAsync(EternalSync.FileAddress(address, file), HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
            if (response.StatusCode != HttpStatusCode.OK)
                throw new HttpRequestException($"the server answered {(int)response.StatusCode}", null, response.StatusCode);

            await using var abort = stall.Token.Register(response.Dispose);
            await using var body = new CountedStream(await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false), file.Bytes, n =>
            {
                stall.CancelAfter(StallLimit);
                arrived(n);
            });
            var unpacked = Unpack(body, file.Pack);
            try
            {
                await using var output = new FileStream(part, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.Asynchronous);
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buffer = new byte[128 * 1024];
                long written = 0;
                int read;
                while ((read = await unpacked.ReadAsync(buffer, stall.Token).ConfigureAwait(false)) > 0)
                {
                    if ((written += read) > file.Size)
                        throw new InvalidDataException("bigger than the list says");
                    sha.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), stall.Token).ConfigureAwait(false);
                }
                if (written != file.Size || Convert.ToHexStringLower(sha.GetHashAndReset()) != file.Sha256)
                    throw new InvalidDataException("doesn't match the list");
            }
            finally
            {
                if (!ReferenceEquals(unpacked, body))
                    await unpacked.DisposeAsync().ConfigureAwait(false);
            }

            var place = $"{Folder}/{file.Path}";
            var target = Path.Combine(modDir, place);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(part, target, overwrite: true);
            var key = Key(address);
            _state.Files.AddOrUpdate(place, _ => Installed(file, target, [key]), (_, old) => Installed(file, target, [.. old.For.Union([key])]));
        }
        catch (Exception) when (stall.IsCancellationRequested && !cancellation.IsCancellationRequested)
        {
            throw new TimeoutException("the download stopped moving");
        }
        finally
        {
            try { File.Delete(part); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static SyncedFile Installed(SyncFile file, string target, string[] servers) =>
        new() { Size = file.Size, Modified = File.GetLastWriteTimeUtc(target).Ticks, Sha256 = file.Sha256, For = servers };

    private static Stream Unpack(Stream body, string pack) => pack switch
    {
        "zst" => new DecompressionStream(body, 0, true, false),
        "bz2" => BZip2Stream.Create(body, SharpCompress.Compressors.CompressionMode.Decompress, false, leaveOpen: true),
        _ => body,
    };

    // Files that another server uses, or that changed after the install, are left alone.
    public long Remove(Uri address, SyncList? keep = null)
    {
        var key = Key(address);
        var kept = keep?.Files.Select(f => $"{Folder}/{f.Path}").ToHashSet(StringComparer.OrdinalIgnoreCase);
        long freed = 0;
        foreach (var (place, file) in _state.Files)
        {
            if (!file.For.Contains(key) || kept?.Contains(place) == true)
                continue;
            file.For = [.. file.For.Where(k => k != key)];
            if (file.For.Length > 0)
                continue;
            var info = new FileInfo(Path.Combine(modDir, place));
            try
            {
                if (info.Exists && info.Length == file.Size && info.LastWriteTimeUtc.Ticks == file.Modified)
                {
                    info.Delete();
                    freed += file.Size;
                    DeleteEmptyFolders(info.Directory);
                }
                _state.Files.TryRemove(place, out _);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                file.For = [key];
                Log.Warn($"Eternal Sync couldn't delete {place}: {e.Message}");
            }
        }
        Save();
        return freed;
    }

    private void DeleteEmptyFolders(DirectoryInfo? folder)
    {
        var root = Path.GetFullPath(Path.Combine(modDir, Folder));
        while (folder is not null && folder.FullName.Length > root.Length && !folder.EnumerateFileSystemInfos().Any())
        {
            folder.Delete();
            folder = folder.Parent;
        }
    }

    private void DeleteStaging()
    {
        try
        {
            if (Directory.Exists(Staging))
                Directory.Delete(Staging, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Eternal Sync couldn't clear staging: {e.Message}");
        }
    }

    private void Save()
    {
        lock (_saving)
            JsonFile.Save(stateFile, _state, SyncStateJson.Default.SyncStateData);
    }

    private static string Key(Uri address) => (address.Host + address.AbsolutePath).TrimEnd('/').ToLowerInvariant();

    private sealed class CountedStream(Stream inner, long limit, Action<long> arrived) : Stream
    {
        private long _total;

        private int Count(int read)
        {
            if (read > 0 && (_total += read) > limit)
                throw new InvalidDataException("bigger than the list says");
            if (read > 0)
                arrived(read);
            return read;
        }

        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));
        public override int Read(Span<byte> buffer) => Count(inner.Read(buffer));
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            Count(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _total; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
