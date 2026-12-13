using System.Globalization;
using Eternal.Core.Engine;
using Eternal.Core.GameBanana;
using Eternal.Core.Logging;

namespace Eternal.Core.Mods;

public sealed record ModUpdate(string ModName, ModKind Kind, Submission Submission, SubmissionFile File);

// Finds library mods whose GameBanana page now offers a newer file than the one installed.
public static class ModUpdates
{
    // Uploaders post variants of a mod as separate files a few minutes apart. Only a file added well after the
    // installed one counts as a new version of it.
    private static readonly TimeSpan SameUpload = TimeSpan.FromHours(1);
    private const int Parallel = 4;

    public static (Section Section, long Submission, long File)? ParseSource(string? source)
    {
        var parts = source?.Split(':');
        if (parts is not { Length: 3 } || parts[0] is not ("gamebanana" or "gamebanana-sound")
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var submission)
            || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var file))
            return null;
        return (parts[0] == "gamebanana-sound" ? Section.Sounds : Section.Mods, submission, file);
    }

    public static ModUpdate? Find(ModEntry entry, SubmissionDetails details)
    {
        if (ParseSource(entry.Source) is not { } source || details.Files.Newest() is not { } newest || newest.Id == source.File)
            return null;
        var installed = details.Files.FirstOrDefault(f => f.Id == source.File);
        if (installed is not null && newest.Added - installed.Added < SameUpload)
            return null;
        return new ModUpdate(entry.Name, entry.Kind, details.Summary, newest);
    }

    // One request per submission, a few at a time. A page that fails to load is skipped.
    public static async Task<IReadOnlyList<ModUpdate>> CheckAsync(IEnumerable<ModEntry> entries,
        Func<Section, long, CancellationToken, Task<SubmissionDetails>> details, CancellationToken cancellation)
    {
        var bySubmission = entries
            .Select(e => (Entry: e, Source: ParseSource(e.Source).GetValueOrDefault()))
            .Where(x => x.Source.Submission > 0)
            .GroupBy(x => (x.Source.Section, x.Source.Submission), x => x.Entry)
            .ToList();
        var found = new List<ModUpdate>();
        using var slots = new SemaphoreSlim(Parallel);
        await Task.WhenAll(bySubmission.Select(async group =>
        {
            await slots.WaitAsync(cancellation).ConfigureAwait(false);
            try
            {
                var page = await details(group.Key.Section, group.Key.Submission, cancellation).ConfigureAwait(false);
                lock (found)
                    found.AddRange(group.Select(e => Find(e, page)).OfType<ModUpdate>());
            }
            catch (GameBananaException ex)
            {
                Log.Info($"Update check for GameBanana {group.Key.Submission} skipped: {ex.Message}");
            }
            finally
            {
                slots.Release();
            }
        })).ConfigureAwait(false);
        return found.OrderBy(u => u.ModName, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
