using Eternal.Core.Logging;

namespace Eternal.Core.GameFiles;

public sealed record CleanupTarget(string Id, string Title, string Summary, IReadOnlyList<string> Paths, long Size);

public sealed record CleanupResult(long Freed, int Failed);

// Files the game and the launcher rebuild or download again on their own, so they can go to the trash.
public static class Cleanup
{
    public static IReadOnlyList<CleanupTarget> Find(string? modDir, string logsDir, string currentLog, IReadOnlyList<string> cacheDirs)
    {
        var targets = new List<CleanupTarget>();
        if (modDir is not null && Directory.Exists(modDir))
        {
            Add(targets, "download", "Downloaded server files", "Maps, sounds and sprays from community servers. Servers send them again when needed.",
                [Path.Combine(modDir, "download")]);
            Add(targets, "soundcache", "Sound caches", "The game rebuilds them on its next start, which takes a little longer.",
                [Path.Combine(modDir, "sound", "sound.cache"), Path.Combine(modDir, "modelsounds.cache"),
                .. Files(modDir, "*.sound.cache")]);
        }

        var currentLogPath = string.IsNullOrEmpty(currentLog) ? null : Path.GetFullPath(currentLog);
        var pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        Add(targets, "logs", "Old launcher logs", "Logs from earlier sessions. The current one stays.",
            [.. Files(logsDir, "*.log*").Where(f => currentLogPath is null || !Path.GetFullPath(f).Equals(currentLogPath, pathComparison))]);

        Add(targets, "images", "Image and preview cache", "Thumbnails and sound previews from GameBanana.",
            [.. cacheDirs.SelectMany(d => Files(d, "*"))]);
        return targets;
    }

    public static CleanupResult Run(IEnumerable<CleanupTarget> targets, Action<string> trash)
    {
        long freed = 0;
        var failed = 0;
        foreach (var path in targets.SelectMany(t => t.Paths))
        {
            var size = SizeOf(path);
            try
            {
                trash(path);
                freed += size;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed++;
                Log.Warn($"Could not move {path} to the trash: {ex.Message}");
            }
        }
        return new CleanupResult(freed, failed);
    }

    private static void Add(List<CleanupTarget> targets, string id, string title, string summary, IReadOnlyList<string> paths)
    {
        var existing = paths.Where(p => File.Exists(p) || Directory.Exists(p)).ToArray();
        var size = existing.Sum(SizeOf);
        if (size > 0)
            targets.Add(new CleanupTarget(id, title, summary, existing, size));
    }

    private static IEnumerable<string> Files(string dir, string pattern) =>
    Directory.Exists(dir) ? Directory.EnumerateFiles(dir, pattern) : [];

    private static long SizeOf(string path)
    {
        try
        {
            if (File.Exists(path))
                return new FileInfo(path).Length;
            return Directory.Exists(path)
            ? new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }).Sum(f => f.Length)
            : 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }
    }
}
