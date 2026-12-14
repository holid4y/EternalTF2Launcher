using System.Net;
using Eternal.Core.Servers;
using SharpCompress.Compressors;
using SharpCompress.Compressors.BZip2;

namespace Eternal.Core.Tests;

public sealed class ServerContentTests : IDisposable
{
    private readonly string _tf = Directory.CreateTempSubdirectory("eternal-content-").FullName;

    public void Dispose() => Directory.Delete(_tf, recursive: true);

    [Fact]
    public void Only_servers_with_the_tag_offer_content()
    {
        Assert.True(ServerContent.Offers(["vanilla", "br", "eternalpack"]));
        Assert.True(ServerContent.Offers(["EternalPack"]));
        Assert.False(ServerContent.Offers(["eternal", "mvm"]));
        Assert.False(ServerContent.Offers([]));
    }

    [Fact]
    public void The_list_keeps_only_game_files_inside_the_game_folder()
    {
        var files = ServerContent.Parse("""
            {"version":1,"files":[
              {"path":"maps/cp_test.bsp","size":10},
              {"path":"models/a/b.mdl","size":5},
              {"path":"maps/cp_test.bsp","size":10},
              {"path":"../../.bashrc.vmt","size":1},
              {"path":"/etc/passwd.vtf","size":1},
              {"path":"C:/x.vtf","size":1},
              {"path":"cfg/autoexec.cfg","size":1},
              {"path":"bin/server.dll","size":1},
              {"path":"materials//x.vmt","size":1},
              {"path":"sound/x.wav","size":-1},
              {"path":"sound/y.mp3"}
            ]}
            """);

        Assert.Equal(["maps/cp_test.bsp", "models/a/b.mdl"], files.Select(f => f.Path));
    }

    [Fact]
    public void A_list_without_files_is_empty()
    {
        Assert.Empty(ServerContent.Parse("{}"));
        Assert.Empty(ServerContent.Parse("""{"files":{}}"""));
    }

    [Fact]
    public void Files_the_game_already_has_with_the_same_size_are_skipped()
    {
        Write("download/maps/a.bsp", 4);
        Write("maps/b.bsp", 3);
        Write("download/maps/c.bsp", 9);

        var plan = ServerContent.Plan([new("maps/a.bsp", 4), new("maps/b.bsp", 3), new("maps/c.bsp", 2), new("maps/d.bsp", 7)], _tf);

        Assert.Equal(["maps/c.bsp", "maps/d.bsp"], plan.Missing.Select(f => f.Path));
        Assert.Equal(9, plan.Bytes);
        Assert.False(plan.Ready);
    }

    [Fact]
    public async Task Downloads_unpack_into_the_download_folder()
    {
        var map = Enumerable.Range(0, 300_000).Select(i => (byte)(i % 251)).ToArray();
        var sound = "robot"u8.ToArray();
        var server = new Files(new()
        {
            ["/maps/cp_test.bsp.bz2"] = Pack(map),
            ["/sound/a%20b.wav.bz2"] = Pack(sound),
        });
        var plan = new ContentPlan([new("maps/cp_test.bsp", map.Length), new("sound/a b.wav", sound.Length)], map.Length + sound.Length);
        long reported = 0;

        var failed = await ServerContent.DownloadAsync(new HttpClient(server), plan, _tf, new Sum(n => Interlocked.Add(ref reported, n)), default);

        Assert.Equal(0, failed);
        Assert.Equal(map, File.ReadAllBytes(Path.Combine(_tf, "download/maps/cp_test.bsp")));
        Assert.Equal(sound, File.ReadAllBytes(Path.Combine(_tf, "download/sound/a b.wav")));
        Assert.Equal(map.Length + sound.Length, reported);
        Assert.True(ServerContent.Plan(plan.Missing, _tf).Ready);
    }

    [Fact]
    public async Task A_file_that_does_not_match_the_list_is_not_kept()
    {
        var server = new Files(new()
        {
            ["/maps/short.bsp.bz2"] = Pack([1, 2, 3]),
            ["/maps/long.bsp.bz2"] = Pack(new byte[50]),
            ["/maps/broken.bsp.bz2"] = [1, 2, 3, 4],
        });
        var plan = new ContentPlan([new("maps/short.bsp", 10), new("maps/long.bsp", 10), new("maps/broken.bsp", 4), new("maps/gone.bsp", 1)], 25);

        var failed = await ServerContent.DownloadAsync(new HttpClient(server), plan, _tf, null, default);

        Assert.Equal(4, failed);
        var folder = Path.Combine(_tf, "download/maps");
        Assert.Empty(Directory.Exists(folder) ? Directory.GetFiles(folder) : []);
    }

    private void Write(string path, int size)
    {
        var file = Path.Combine(_tf, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, new byte[size]);
    }

    private static byte[] Pack(byte[] data)
    {
        using var output = new MemoryStream();
        using (var bz = BZip2Stream.Create(output, CompressionMode.Compress, false, leaveOpen: true))
            bz.Write(data);
        return output.ToArray();
    }

    private sealed class Sum(Action<long> add) : IProgress<long>
    {
        public void Report(long value) => add(value);
    }

    private sealed class Files(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(files.TryGetValue(request.RequestUri!.AbsolutePath, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }
}
