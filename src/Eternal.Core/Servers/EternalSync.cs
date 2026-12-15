using System.Text.Json;
using System.Text.RegularExpressions;

namespace Eternal.Core.Servers;

// Bytes is the size of the packed copy. Pack is its extension, empty when the file isn't packed.
public sealed record SyncFile(string Path, long Size, string Sha256, string Pack, long Bytes);

public sealed record SyncList(string Name, IReadOnlyList<SyncFile> Files)
{
    public long Size { get; } = Files.Sum(f => f.Size);
}

// The list comes from whoever runs the server, so entries outside the game's folders and file types are dropped.
// eternal-sync/eternal-sync.py writes it.
public static partial class EternalSync
{
    public const string TagPrefix = "esync:";
    public const string ListName = "eternal-sync.json";
    public const int MaxFiles = 50_000;
    public const long MaxFileSize = 2L * 1024 * 1024 * 1024;
    private const int MaxListBytes = 24 * 1024 * 1024;
    private const int MaxName = 64;

    private static readonly Dictionary<string, string[]> Types = new(StringComparer.OrdinalIgnoreCase)
    {
        ["maps"] = [".bsp"],
        ["materials"] = [".vmt", ".vtf"],
        ["models"] = [".mdl", ".vvd", ".vtx", ".phy", ".ani"],
        ["particles"] = [".pcf"],
        ["sound"] = [".wav", ".mp3", ".ogg"],
    };

    // host.name or host.name/folder. IP addresses and ports don't match.
    [GeneratedRegex(@"^(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z](?:[a-z0-9-]{0,61}[a-z0-9])(?:/[a-z0-9_~-][a-z0-9._~-]*)*/?$", RegexOptions.IgnoreCase)]
    private static partial Regex Address();

    [GeneratedRegex("^[0-9a-f]{64}$", RegexOptions.IgnoreCase)]
    private static partial Regex Hash();

    [GeneratedRegex(@"^(con|prn|aux|nul|com\d|lpt\d)(\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex WindowsDevice();

    public static Uri? AddressOf(IEnumerable<string> tags)
    {
        foreach (var tag in tags)
        {
            var text = tag.Trim();
            if (!text.StartsWith(TagPrefix, StringComparison.OrdinalIgnoreCase))
                continue;
            var address = text[TagPrefix.Length..];
            if (address.Length <= 120 && Address().IsMatch(address))
                return new Uri($"https://{address.TrimEnd('/')}/");
        }
        return null;
    }

    public static async Task<SyncList> FetchAsync(HttpClient http, Uri address, CancellationToken cancellation)
    {
        using var response = await http.GetAsync(new Uri(address, ListName), HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return Parse(await Http.ReadCappedAsync(response.Content, MaxListBytes, cancellation).ConfigureAwait(false));
    }

    public static SyncList Parse(byte[] json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format)
            || !format.TryGetInt32(out var version) || version != 1)
            throw new InvalidDataException("The list is in a format this version doesn't know.");
        if (!root.TryGetProperty("files", out var files) || files.ValueKind != JsonValueKind.Array || files.GetArrayLength() > MaxFiles)
            throw new InvalidDataException("The list has no files or too many.");

        var list = new List<SyncFile>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in files.EnumerateArray())
        {
            if (Text(entry, "path") is { } path && IsSafe(path)
                && Text(entry, "sha256") is { } hash && Hash().IsMatch(hash)
                && Text(entry, "pack") is "zst" or "bz2" or ""
                && Number(entry, "size") is > 0 and <= MaxFileSize and var size
                && Number(entry, "bytes") is > 0 and <= MaxFileSize and var bytes
                && seen.Add(path))
                list.Add(new SyncFile(path, size, hash.ToLowerInvariant(), Text(entry, "pack")!, bytes));
        }
        if (list.Count == 0)
            throw new InvalidDataException("The list has no file the game can use.");
        return new SyncList(CleanName(Text(root, "name")), list);
    }

    internal static bool IsSafe(string path)
    {
        var parts = path.Split('/');
        return parts.Length > 1
            && path.Length < 200
            && Types.TryGetValue(parts[0], out var types)
            && types.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase)
            && !path.Any(c => char.IsControl(c) || c is '<' or '>' or ':' or '"' or '|' or '?' or '*' or '\\')
            && parts.All(p => p.Length > 0 && p.Trim(' ', '.') == p && !WindowsDevice().IsMatch(p));
    }

    // ?v= so a CDN can't answer with the previous version of a file.
    public static Uri FileAddress(Uri address, SyncFile file) =>
        new(address, string.Join('/', file.Path.Split('/').Select(Uri.EscapeDataString))
            + (file.Pack.Length > 0 ? "." + file.Pack : "") + "?v=" + file.Sha256[..12]);

    private static string CleanName(string? name)
    {
        var clean = new string([.. (name ?? "").Where(c => !char.IsControl(c))]).Trim();
        return clean.Length > MaxName ? clean[..MaxName].TrimEnd() + "…" : clean;
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static long? Number(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : null;
}
