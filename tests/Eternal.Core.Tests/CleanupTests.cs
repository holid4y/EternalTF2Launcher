using Eternal.Core.GameFiles;
using Eternal.Core.Platform;
using Xunit;

namespace Eternal.Core.Tests;

public sealed class CleanupTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("eternal-cleanup-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Put(string relative, int bytes)
    {
        var path = Path.Combine(_root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[bytes]);
        return path;
    }

    [Fact]
    public void Only_what_gets_rebuilt_is_offered_with_its_size()
    {
        Put("tf/download/maps/pl_x.bsp", 100);
        Put("tf/download/user_custom/aa/spray.dat", 20);
        Put("tf/sound/sound.cache", 7);
        Put("tf/tf2_misc.vpk.sound.cache", 3);
        Put("tf/custom/hud/info.vdf", 50);
        Put("tf/cfg/autoexec.cfg", 50);
        var current = Put("logs/launcher.log", 9);
        Put("logs/launcher.log.1", 11);
        Put("cache/images/a.img", 5);

        var targets = Cleanup.Find(Path.Combine(_root, "tf"), Path.Combine(_root, "logs"), current,
            [Path.Combine(_root, "cache", "images"), Path.Combine(_root, "cache", "previews")]);

        Assert.Equal(["download", "soundcache", "logs", "images"], targets.Select(t => t.Id));
        Assert.Equal([120L, 10L, 11L, 5L], targets.Select(t => t.Size));
        Assert.DoesNotContain(targets.SelectMany(t => t.Paths), p => p.Contains("custom") || p.Contains("cfg") || p == current);
    }

    [Fact]
    public void Empty_categories_and_a_missing_game_folder_offer_nothing()
    {
        Put("tf/download/.keep", 0);
        Assert.Empty(Cleanup.Find(Path.Combine(_root, "tf"), Path.Combine(_root, "logs"), "", []));
        Assert.Empty(Cleanup.Find(null, Path.Combine(_root, "nope"), "", []));
    }

    [Fact]
    public void A_file_that_cannot_be_trashed_is_counted_and_the_rest_still_go()
    {
        var kept = Put("logs/a.log.1", 4);
        var gone = Put("logs/b.log.1", 6);
        var target = new CleanupTarget("logs", "", "", [kept, gone], 10);

        var result = Cleanup.Run([target], path =>
        {
            if (path == kept)
                throw new IOException("in use");
            File.Delete(path);
        });

        Assert.Equal(new CleanupResult(6, 1), result);
    }

    [Fact]
    public void A_folder_goes_to_the_trash_whole()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows uses the Recycle Bin, not the freedesktop trash.");
        Put("tf/download/maps/pl_x.bsp", 8);

        var moved = Trash.MoveToFreedesktopTrash(Path.Combine(_root, "tf", "download"), Path.Combine(_root, "Trash"));

        Assert.False(Directory.Exists(Path.Combine(_root, "tf", "download")));
        Assert.Equal(8, new FileInfo(Path.Combine(moved, "maps", "pl_x.bsp")).Length);
        Assert.True(File.Exists(Path.Combine(_root, "Trash", "info", "download.trashinfo")));
    }
}
