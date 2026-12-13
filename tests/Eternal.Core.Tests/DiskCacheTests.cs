using Eternal.Core.Persistence;
using Xunit;

namespace Eternal.Core.Tests;

public sealed class DiskCacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "eternal-cache-" + Guid.NewGuid().ToString("N")[..8]);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task A_stored_file_is_found_again_under_its_url()
    {
        var cache = new DiskCache(_root, ".snd", 1024);
        var file = await cache.StoreAsync("https://gamebanana.com/a.mp3", [1, 2, 3]);

        Assert.Equal(file, cache.Find("https://gamebanana.com/a.mp3"));
        Assert.Null(cache.Find("https://gamebanana.com/b.mp3"));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(file));
        Assert.Empty(Directory.GetFiles(_root, "*.part"));
    }

    [Fact]
    public async Task Trim_drops_the_file_used_longest_ago_not_the_one_stored_first()
    {
        var cache = new DiskCache(_root, ".snd", 200);
        var first = await cache.StoreAsync("https://gamebanana.com/1", new byte[100]);
        var second = await cache.StoreAsync("https://gamebanana.com/2", new byte[100]);
        File.SetLastWriteTimeUtc(first, DateTime.UtcNow.AddDays(-2));
        File.SetLastWriteTimeUtc(second, DateTime.UtcNow.AddDays(-1));
        cache.Find("https://gamebanana.com/1");
        await cache.StoreAsync("https://gamebanana.com/3", new byte[100]);

        cache.Trim();

        Assert.True(File.Exists(first));
        Assert.False(File.Exists(second));
        Assert.Equal(200, cache.Size());
    }

    [Fact]
    public void Trim_and_size_before_anything_is_stored()
    {
        var cache = new DiskCache(_root, ".snd", 10);
        cache.Trim();
        Assert.Equal(0, cache.Size());
        Assert.False(Directory.Exists(_root));
    }
}
