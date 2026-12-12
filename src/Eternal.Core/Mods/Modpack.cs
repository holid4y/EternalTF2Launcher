using System.Text.Json;
using System.Text.Json.Serialization;
using Eternal.Core.Engine;
using Eternal.Core.Persistence;
using Eternal.Core.Profiles;

namespace Eternal.Core.Mods;

public sealed class ModpackMod
{
    public string Name { get; set; } = "";
    public ModKind Kind { get; set; }

    // A GameBanana source, gamebanana:<submission>:<file>, with the file left out when the pack came from a
    // collection. A pack holds no files, only where to get them. Installing takes the newest file.
    public string Source { get; set; } = "";

    // The gamebanana:<submission>: part, which stays the same when the mod gets a newer file.
    [JsonIgnore]
    public string SubmissionPrefix => Source[..(Source.LastIndexOf(':') + 1)];
}

public sealed partial class Modpack : IJsonOnDeserialized
{
    public const string FormatName = "eternal-modpack";
    public const int MaxMods = 300;

    public string Format { get; set; } = FormatName;
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public List<ModpackMod> Mods { get; set; } = [];

    void IJsonOnDeserialized.OnDeserialized()
    {
        if (Format != FormatName)
            throw new JsonException("Not a modpack.");
        if (Name.Trim().Length is 0 or > 80)
            throw new JsonException("A modpack needs a name of up to 80 characters.");
        if (Description is { Length: > 2000 })
            throw new JsonException("The modpack's description is too long.");
        JsonChecks.NoEmptyEntries(Mods, "mods");
        if (Mods.Count is 0 or > MaxMods)
            throw new JsonException($"A modpack holds between 1 and {MaxMods} mods.");
        if (Mods.Any(m => m.Name.Trim().Length is 0 or > 128 || !PackSource().IsMatch(m.Source)))
            throw new JsonException("A mod in this pack has no name or doesn't come from GameBanana.");
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^gamebanana(?:-sound)?:\d{1,12}:\d{0,12}$")]
    private static partial System.Text.RegularExpressions.Regex PackSource();

    // A pack of the library mods that came from GameBanana. The others can't be fetched by someone else.
    public static Modpack FromLibrary(string name, IEnumerable<ModEntry> entries) => new()
    {
        Name = name.Trim(),
        Mods = entries.Where(e => ProfileMods.IsShareableSource(e.Source))
            .DistinctBy(e => e.Source)
            .Select(e => new ModpackMod { Name = e.Name, Kind = e.Kind, Source = e.Source! })
            .ToList(),
    };

    // The library mods that came from this pack's submissions, whatever file of them is installed.
    public IReadOnlyList<ModEntry> InstalledFrom(IEnumerable<ModEntry> entries)
    {
        var prefixes = Mods.Select(m => m.SubmissionPrefix).ToHashSet(StringComparer.Ordinal);
        return entries.Where(e => e.Source is { } source && prefixes.Contains(source[..(source.LastIndexOf(':') + 1)])).ToList();
    }
}

public sealed class ModpackList
{
    public List<Modpack> Packs { get; set; } = [];
}

public static class ModpackCodec
{
    public const string Prefix = "ETERNALPACK1:";

    public static string ToJson(Modpack pack) => JsonSerializer.Serialize(pack, ModJson.Default.Modpack);

    public static Modpack FromJson(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, ModJson.Default.Modpack) ?? throw new InvalidDataException("That file doesn't hold a modpack.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"That isn't a modpack the launcher can read: {ex.Message}", ex);
        }
    }

    public static string Encode(Modpack pack) => ShareCode.Pack(Prefix, ToJson(pack));

    public static Modpack Decode(string code) => FromJson(ShareCode.Unpack(Prefix, code, "modpack"));
}

// The player's own modpacks, kept per game in modpacks.json.
public sealed class ModpackStore
{
    private readonly string _path;
    private readonly LoadOutcome _loaded;

    public ModpackStore(string path)
    {
        _path = path;
        Packs = JsonFile.Load(path, ModJson.Default.ModpackList, () => new ModpackList(), out _loaded).Packs;
    }

    public List<Modpack> Packs { get; }

    public void Save()
    {
        if (!_loaded.CanSave)
            throw new IOException($"{Path.GetFileName(_path)} couldn't be read, so it is left as it is.");
        JsonFile.Save(_path, new ModpackList { Packs = Packs }, ModJson.Default.ModpackList);
    }
}
