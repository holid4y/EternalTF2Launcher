using Eternal.Core.GameFiles;
using Eternal.Core.Mods;
using Xunit;

namespace Eternal.Core.Tests;

public sealed class HealthCheckTests : IDisposable
{
    private readonly string _tf = Directory.CreateTempSubdirectory("eternal-health-").FullName;

    public void Dispose() => Directory.Delete(_tf, recursive: true);

    private HealthInput Input(bool? wine = true, int overlaps = 0, PreloadStatus? preload = null, string? dir = "") =>
        new("TF2", "tf", dir == "" ? _tf : dir, Mods: true, wine, preload ?? new PreloadStatus(PreloadPhase.Idle, "Up to date."), overlaps);

    private static HealthLevel Level(IReadOnlyList<HealthItem> items, string title) => items.Single(i => i.Title == title).Level;

    [Fact]
    public void A_folder_that_is_not_the_game_stops_the_check_early()
    {
        Assert.Equal(HealthLevel.Problem, HealthCheck.Run(Input(dir: null)).Single().Level);

        var items = HealthCheck.Run(Input());
        Assert.Equal(HealthLevel.Problem, Level(items, "Game folder"));
        Assert.Equal(HealthLevel.Problem, Level(items, HealthCheck.MiscVpk));
    }

    [Fact]
    public void A_healthy_install_reports_everything_good()
    {
        File.WriteAllText(Path.Combine(_tf, "gameinfo.txt"), "\"GameInfo\" {}");
        Directory.CreateDirectory(Path.Combine(_tf, "custom"));
        File.WriteAllBytes(Path.Combine(_tf, HealthCheck.MiscVpk), [0x34, 0x12, 0xAA, 0x55, 1, 0, 0, 0, 1, 0, 0, 0, 0]);

        var items = HealthCheck.Run(Input(preload: new PreloadStatus(PreloadPhase.Idle, "Ready.") { AppliedAt = DateTimeOffset.Now, ActiveMods = 3 }));

        Assert.All(items, i => Assert.Equal(HealthLevel.Good, i.Level));
        Assert.Empty(Directory.EnumerateFileSystemEntries(Path.Combine(_tf, "custom")));
    }

    [Fact]
    public void Missing_wine_conflicts_and_a_failed_preload_are_flagged()
    {
        File.WriteAllText(Path.Combine(_tf, "gameinfo.txt"), "");
        File.WriteAllText(Path.Combine(_tf, HealthCheck.MiscVpk), "not a vpk");

        var items = HealthCheck.Run(Input(wine: false, overlaps: 2, preload: new PreloadStatus(PreloadPhase.Failed, "Build failed.")));

        Assert.Equal(HealthLevel.Warning, Level(items, "Custom folder"));
        Assert.Equal(HealthLevel.Problem, Level(items, HealthCheck.MiscVpk));
        Assert.Equal(HealthLevel.Warning, Level(items, "Wine"));
        Assert.Contains("2 pairs", items.Single(i => i.Title == "Mod conflicts").Detail);
        Assert.Equal(HealthLevel.Problem, Level(items, "Last preload"));
    }

    [Fact]
    public void A_preload_that_never_ran_still_says_so()
    {
        var item = HealthCheck.Run(Input(preload: new PreloadStatus(PreloadPhase.Idle, ""))).Single(i => i.Title == "Last preload");
        Assert.Equal("Not run yet.", item.Detail);
    }
}
