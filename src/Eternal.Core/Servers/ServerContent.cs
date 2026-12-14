using System.Text;
using System.Text.Json;
using SharpCompress.Compressors.BZip2;

namespace Eternal.Core.Servers;

public sealed record ContentFile(string Path, long Size);

public sealed record ContentPlan(IReadOnlyList<ContentFile> Missing, long Bytes)
{
    public bool Ready => Missing.Count == 0;
}

// Servers tagged "eternalpack" list everything a player would download from them (maps, models,
// sounds) on their FastDL. The launcher gets it all before joining, so the game loads straight
// in instead of downloading file by file on the loading screen, and so does every map change.
public static class ServerContent
{
    public const string Tag = "eternalpack";
    public static readonly Uri Manifest = new("https://fastdl.redeeternal.com.br/eternal-content.json");

    private const int ManifestCap = 16 * 1024 * 1024;
    private const int Parallel = 4;

    // What the game accepts from a server; anything else in a list is ignored.
    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bsp", ".nav", ".mdl", ".vvd", ".vtx", ".phy", ".ani", ".vtf", ".vmt", ".wav", ".mp3", ".ogg", ".pcf",
    };

    public static bool Offers(IEnumerable<string> tags) =>
        tags.Any(t => string.Equals(t.Trim(), Tag, StringComparison.OrdinalIgnoreCase));

    public static async Task<IReadOnlyList<ContentFile>> FetchAsync(HttpClient http, CancellationToken cancellation)
    {
        using var response = await http.GetAsync(Manifest, HttpCompletionOption.ResponseHeadersRead, cancellation);
        response.EnsureSuccessStatusCode();
        var bytes = await Http.ReadCappedAsync(response.Content, ManifestCap, cancellation);
        return Parse(Encoding.UTF8.GetString(bytes));
    }

    public static IReadOnlyList<ContentFile> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array)
            return [];
        var list = new List<ContentFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files.EnumerateArray())
        {
            if (file.ValueKind != JsonValueKind.Object
                || !file.TryGetProperty("path", out var p) || p.ValueKind != JsonValueKind.String
                || !file.TryGetProperty("size", out var s) || !s.TryGetInt64(out var size) || size < 0)
                continue;
            var path = p.GetString()!.Replace('\\', '/');
            if (IsSafe(path) && seen.Add(path))
                list.Add(new ContentFile(path, size));
        }
        return list;
    }

    // Relative, inside the game folder, and a file type the game downloads itself.
    internal static bool IsSafe(string path) =>
        path.Length is > 0 and < 260
        && !path.StartsWith('/')
        && !path.Contains(':')
        && path.Split('/').All(part => part.Length > 0 && part != "." && part != "..")
        && Allowed.Contains(System.IO.Path.GetExtension(path));

    // A file counts as there when the game already has it with the same size, downloaded or not.
    public static ContentPlan Plan(IReadOnlyList<ContentFile> files, string tfDir)
    {
        var missing = files.Where(f => !Has(Target(tfDir, f.Path), f.Size) && !Has(System.IO.Path.Combine(tfDir, f.Path), f.Size)).ToList();
        return new ContentPlan(missing, missing.Sum(f => f.Size));
    }

    private static bool Has(string file, long size)
    {
        var info = new FileInfo(file);
        return info.Exists && info.Length == size;
    }

    private static string Target(string tfDir, string path) => System.IO.Path.Combine(tfDir, "download", path);

    // Returns how many files failed; the rest are in place. Progress reports bytes written.
    public static async Task<int> DownloadAsync(HttpClient http, ContentPlan plan, string tfDir, IProgress<long>? progress, CancellationToken cancellation)
    {
        var failed = 0;
        await System.Threading.Tasks.Parallel.ForEachAsync(plan.Missing,
            new ParallelOptions { MaxDegreeOfParallelism = Parallel, CancellationToken = cancellation },
            async (file, token) =>
            {
                try
                {
                    await FetchFileAsync(http, file, tfDir, progress, token);
                }
                catch (Exception e) when (e is not OperationCanceledException)   // a bad file never stops the others
                {
                    Logging.Log.Warn($"Server content {file.Path}: {e.Message}");
                    Interlocked.Increment(ref failed);
                }
            });
        return failed;
    }

    private static async Task FetchFileAsync(HttpClient http, ContentFile file, string tfDir, IProgress<long>? progress, CancellationToken cancellation)
    {
        var url = new Uri(Manifest, string.Join('/', file.Path.Split('/').Select(Uri.EscapeDataString)) + ".bz2");
        var target = Target(tfDir, file.Path);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
        var part = target + ".part";
        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellation);
            response.EnsureSuccessStatusCode();
            long written = 0;
            await using (var body = await response.Content.ReadAsStreamAsync(cancellation))
            await using (var unpacked = BZip2Stream.Create(body, SharpCompress.Compressors.CompressionMode.Decompress, false))
            await using (var output = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await unpacked.ReadAsync(buffer, cancellation)) > 0)
                {
                    written += read;
                    if (written > file.Size)
                        throw new InvalidDataException("bigger than the list says");
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellation);
                    progress?.Report(read);
                }
            }
            if (written != file.Size)
                throw new InvalidDataException($"{written} bytes, the list says {file.Size}");
            File.Move(part, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(part))
                File.Delete(part);
        }
    }
}
