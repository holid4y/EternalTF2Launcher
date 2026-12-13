using System.Globalization;
using Eternal.Core.Mods;
using Eternal.Core.Settings;

namespace Eternal.Core.GameFiles;

public enum HealthLevel { Good, Warning, Problem }

public sealed record HealthItem(string Title, HealthLevel Level, string Detail);

public sealed record HealthInput(string GameName, string ModDirName, string? ModDir, bool Mods, bool? WineAvailable, PreloadStatus Preload, int Overlaps);

public static class HealthCheck
{
    public const string MiscVpk = "tf2_misc_dir.vpk";

    public static IReadOnlyList<HealthItem> Run(HealthInput input)
    {
        var items = new List<HealthItem>();
        var dir = input.ModDir;
        if (dir is null || !Directory.Exists(dir))
        {
            items.Add(new("Game folder", HealthLevel.Problem, $"No {input.GameName} folder is set. Pick it under Game."));
            return items;
        }
        var gameInfo = File.Exists(Path.Combine(dir, "gameinfo.txt"));
        items.Add(gameInfo
            ? new("Game folder", HealthLevel.Good, dir)
            : new("Game folder", HealthLevel.Problem, $"gameinfo.txt is missing, so this isn't the {input.ModDirName} folder. Verify the game files in Steam."));
        if (!input.Mods)
            return items;

        items.Add(Writable(Path.Combine(dir, "custom")));
        items.Add(MiscArchive(Path.Combine(dir, MiscVpk)));
        if (input.WineAvailable == false)
            items.Add(new("Wine", HealthLevel.Warning, "Not installed, so QuickPrecache is skipped and some custom models may not show on map props."));
        else if (input.WineAvailable == true)
            items.Add(new("Wine", HealthLevel.Good, "Installed. QuickPrecache runs."));
        items.Add(input.Overlaps == 0
            ? new("Mod conflicts", HealthLevel.Good, "No enabled mods replace the same files.")
            : new("Mod conflicts", HealthLevel.Warning, $"{Count(input.Overlaps, "pair")} of enabled mods replace the same files. The one higher in the list wins."));
        items.Add(Preload(input.Preload));
        return items;
    }

    private static HealthItem Writable(string custom)
    {
        if (!Directory.Exists(custom))
            return new("Custom folder", HealthLevel.Warning, "Doesn't exist yet. The launcher creates it with the first mod.");
        try
        {
            var probe = Path.Combine(custom, $".eternal-write-{Guid.NewGuid():N}");
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return new("Custom folder", HealthLevel.Good, "The launcher can write mods there.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new("Custom folder", HealthLevel.Problem, $"Can't write to {custom}: {ex.Message}");
        }
    }

    private static HealthItem MiscArchive(string path)
    {
        if (!File.Exists(path))
            return new(MiscVpk, HealthLevel.Problem, "Missing. Verify the game files in Steam.");
        try
        {
            Vpk.Read(path, "scripts/hudlayout.res");
            return new(MiscVpk, HealthLevel.Good, "Readable.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new(MiscVpk, HealthLevel.Problem, $"Unreadable ({ex.Message}). Restore vanilla, then verify the game files in Steam.");
        }
    }

    private static HealthItem Preload(PreloadStatus status) => status.Phase switch
    {
        PreloadPhase.Failed or PreloadPhase.Blocked => new("Last preload", HealthLevel.Problem, status.Message),
        _ when status.Warnings.Count > 0 => new("Last preload", HealthLevel.Warning, $"{status.Message} {Count(status.Warnings.Count, "warning")}."),
        _ when status.AppliedAt is { } at => new("Last preload", HealthLevel.Good,
            $"Applied {at.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)} with {Count(status.ActiveMods, "mod")}."),
        _ => new("Last preload", HealthLevel.Good, status.Message is "" ? "Not run yet." : status.Message),
    };

    private static string Count(int n, string noun) => $"{n} {noun}{(n == 1 ? "" : "s")}";
}
