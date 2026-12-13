namespace Eternal.Core.GameBanana;

// GameBanana keeps mods and sounds as separate submission types, each with its own ids and categories.
public enum Section { Mods, Sounds }

public enum BrowseSort { MostDownloaded, MostLiked, MostViewed, RecentlyUpdated, Newest, Name }

public sealed record Category(long Id, string Name, int ItemCount, int ChildCount);

public sealed record BrowseQuery(Section Section, long? CategoryId = null, string Search = "", BrowseSort Sort = BrowseSort.MostDownloaded, int Page = 1);

public sealed record BrowsePage(IReadOnlyList<Submission> Items, int Total, int Page, int PageCount);

public sealed record Submission(
    long Id,
    Section Section,
    string Name,
    string Author,
    string? Thumbnail,
    string Category,
    DateTimeOffset Updated,
    int Likes,
    int Views,
    bool CasualReady,
    bool Obsolete,
    bool Adult,
    string? AudioUrl = null)
{
    public string Url => $"https://gamebanana.com/{(Section == Section.Sounds ? "sounds" : "mods")}/{Id}";

    // What Source records for mods installed from this submission.
    public string SourcePrefix => Section == Section.Sounds ? $"gamebanana-sound:{Id}:" : $"gamebanana:{Id}:";
}

public static class SubmissionFilter
{
    public static IEnumerable<Submission> Visible(this IEnumerable<Submission> items, bool showAdult) =>
        showAdult ? items : items.Where(s => !s.Adult);
}

public sealed record SubmissionDetails(
    Submission Summary,
    string Text,
    IReadOnlyList<string> Screenshots,
    string? AudioPreview,
    int Downloads,
    string? Version,
    IReadOnlyList<SubmissionFile> Files,
    IReadOnlyList<string>? VideoLinks = null)
{
    public IReadOnlyList<string> Videos => VideoLinks ?? [];
}

public enum FileScan { Clean, Pending, Flagged }

public static class SubmissionFiles
{
    // The file the launcher installs when nobody picked one: the newest it may download.
    public static SubmissionFile? Newest(this IEnumerable<SubmissionFile> files) => files.Where(f => f.CanInstall).MaxBy(f => f.Added);
}

public sealed record Collection(long Id, string Name, string Author, string? Thumbnail, int ItemCount, int Likes, DateTimeOffset Updated)
{
    public string Url => $"https://gamebanana.com/collections/{Id}";
}

public sealed record CollectionPage(IReadOnlyList<Collection> Items, int Total, int Page, int PageCount);

// A collection's description and the mods and sounds in it. Other kinds of submission are left out.
public sealed record CollectionContents(string Text, IReadOnlyList<Submission> Items, int Total);

public sealed record SubmissionFile(long Id, string Name, long Size, string? Description, DateTimeOffset Added, int Downloads, string? Md5, FileScan Scan)
{
    public string DownloadUrl => $"https://gamebanana.com/dl/{Id}";
    public bool CanInstall => Scan == FileScan.Clean && GameBananaClient.IsInstallable(Name) && Size <= GameBananaClient.MaxDownloadBytes;
}
