using System.Security.Cryptography;
using System.Text;
using Eternal.Core.Logging;

namespace Eternal.Core.Persistence;

// Files kept under a hash of their URL. A hit refreshes the file's write time, so Trim drops what was used longest
// ago.
public sealed class DiskCache(string directory, string extension, long budget)
{
    public string Directory => directory;
    public long Budget => budget;

    public string FileFor(string url) =>
        Path.Combine(directory, Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(url)))[..24] + extension);

    public string? Find(string url)
    {
        var file = FileFor(url);
        if (!File.Exists(file))
            return null;
        try
        {
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Debug($"Cached file {Path.GetFileName(file)} not refreshed: {ex.Message}");
        }
        return file;
    }

    public async Task<string> StoreAsync(string url, byte[] contents, CancellationToken cancellation = default)
    {
        var file = FileFor(url);
        System.IO.Directory.CreateDirectory(directory);
        var partial = $"{file}.{Guid.NewGuid():N}.part";
        try
        {
            await File.WriteAllBytesAsync(partial, contents, cancellation).ConfigureAwait(false);
            File.Move(partial, file, overwrite: true);
        }
        finally
        {
            File.Delete(partial);
        }
        return file;
    }

    public long Size() => System.IO.Directory.Exists(directory)
        ? new DirectoryInfo(directory).EnumerateFiles("*" + extension).Sum(f => f.Length)
        : 0;

    public void Trim()
    {
        if (!System.IO.Directory.Exists(directory))
            return;
        var kept = 0L;
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*" + extension).OrderByDescending(f => f.LastWriteTimeUtc))
        {
            kept += file.Length;
            if (kept <= budget)
                continue;
            // Windows refuses to delete a file another reader still has open. It goes on a later trim.
            try
            {
                file.Delete();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Log.Debug($"Cached file {file.Name} kept: {ex.Message}");
            }
        }
    }
}
