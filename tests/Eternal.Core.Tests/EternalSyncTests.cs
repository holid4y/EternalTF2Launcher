using System.Net;
using System.Security.Cryptography;
using System.Text;
using Eternal.Core.Servers;
using SharpCompress.Compressors;
using SharpCompress.Compressors.BZip2;
using SharpCompress.Compressors.ZStandard;

namespace Eternal.Core.Tests;

public sealed class EternalSyncTests : IDisposable
{
    private static readonly Uri Address = new("https://files.example.com/tf2/");
    private static readonly Uri Other = new("https://other.example.com/");

    private readonly string _root = Directory.CreateTempSubdirectory("eternal-sync-").FullName;
    private readonly string _tf;

    public EternalSyncTests() => _tf = Directory.CreateDirectory(Path.Combine(_root, "tf")).FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Theory]
    [InlineData("esync:fastdl.example.com", "https://fastdl.example.com/")]
    [InlineData(" ESYNC:Files.Example.com/tf2/ ", "https://files.example.com/tf2/")]
    [InlineData("esync:a.example.com/fastdl/tf", "https://a.example.com/fastdl/tf/")]
    public void The_tag_gives_the_address(string tag, string expected) =>
        Assert.Equal(new Uri(expected), EternalSync.AddressOf(["vanilla", tag]));

    [Theory]
    [InlineData("eternal")]
    [InlineData("esync:")]
    [InlineData("esync:localhost")]
    [InlineData("esync:192.168.0.1")]
    [InlineData("esync:example.com:8080")]
    [InlineData("esync:user@example.com")]
    [InlineData("esync:example.com/../x")]
    [InlineData("esync:example.com/a?b=c")]
    [InlineData("esync:http://example.com")]
    public void Other_addresses_are_refused(string tag) => Assert.Null(EternalSync.AddressOf([tag]));

    [Theory]
    [InlineData("maps/cp_test.bsp", true)]
    [InlineData("materials/models/a b/skin.vmt", true)]
    [InlineData("sound/vo/hi.mp3", true)]
    [InlineData("cfg/autoexec.cfg", false)]
    [InlineData("maps/evil.exe", false)]
    [InlineData("maps/script.cfg", false)]
    [InlineData("../maps/a.bsp", false)]
    [InlineData("maps/../../a.bsp", false)]
    [InlineData("/maps/a.bsp", false)]
    [InlineData("maps//a.bsp", false)]
    [InlineData("maps/C:a.bsp", false)]
    [InlineData("maps\\a.bsp", false)]
    [InlineData("maps/con.bsp", false)]
    [InlineData("materials/aux/a.vmt", false)]
    [InlineData("materials/a /a.vmt", false)]
    [InlineData("custom/mod/maps/a.bsp", false)]
    public void Only_game_files_inside_the_game_are_taken(string path, bool safe) => Assert.Equal(safe, EternalSync.IsSafe(path));

    [Fact]
    public void Bad_entries_are_left_out_of_the_list()
    {
        var hash = new string('a', 64);
        var list = Parse($$"""
            {"format":1,"name":"My\u0007 server","files":[
              {"path":"maps/a.bsp","size":4,"sha256":"{{hash}}","pack":"zst","bytes":3},
              {"path":"MAPS/A.bsp","size":4,"sha256":"{{hash}}","pack":"zst","bytes":3},
              {"path":"maps/b.bsp","size":4,"sha256":"abc","pack":"zst","bytes":3},
              {"path":"maps/c.bsp","size":4,"sha256":"{{hash}}","pack":"exe","bytes":3},
              {"path":"maps/d.bsp","size":-4,"sha256":"{{hash}}","pack":"","bytes":3},
              {"path":"maps/e.bsp","size":99999999999,"sha256":"{{hash}}","pack":"","bytes":3},
              {"path":"maps/f.bsp","size":"4","sha256":"{{hash}}","pack":"","bytes":3},
              "x", null, {"path":7}
            ]}
            """);

        Assert.Equal("maps/a.bsp", Assert.Single(list.Files).Path);
        Assert.Equal("My server", list.Name);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""{"format":2,"files":[]}""")]
    [InlineData("""{"format":1}""")]
    [InlineData("""{"format":1,"files":[]}""")]
    public void A_list_without_usable_files_is_an_error(string json) => Assert.Throws<InvalidDataException>(() => Parse(json));

    [Theory]
    [InlineData("zst")]
    [InlineData("bz2")]
    [InlineData("")]
    public async Task Files_are_installed_and_the_next_check_finds_them(string pack)
    {
        var map = Enumerable.Range(0, 400_000).Select(i => (byte)(i % 251)).ToArray();
        var web = new Web();
        var list = new SyncList("", [web.Add("maps/cp_test.bsp", map, pack), web.Add("sound/a b.wav", "robot"u8.ToArray(), pack)]);
        var folder = NewFolder();
        var plan = await folder.CheckAsync(list, false, null, default);
        var arrived = new Sum();

        var failed = await folder.InstallAsync(web.Client, Address, plan, arrived, null, default);

        Assert.Equal(0, failed);
        Assert.Equal(map, File.ReadAllBytes(InDownload("maps/cp_test.bsp")));
        Assert.Equal(plan.Bytes, arrived.Total);
        Assert.False(Directory.Exists(InDownload(".eternal-sync")));
        Assert.True((await folder.CheckAsync(list, false, null, default)).Ready);
        Assert.True((await NewFolder().CheckAsync(list, true, null, default)).Ready);
    }

    [Fact]
    public async Task A_file_with_the_same_size_and_other_content_is_replaced()
    {
        var web = new Web();
        var list = new SyncList("", [web.Add("materials/a.vmt", "new!"u8.ToArray(), "")]);
        Directory.CreateDirectory(InDownload("materials"));
        File.WriteAllText(InDownload("materials/a.vmt"), "old!");
        var folder = NewFolder();

        var plan = await folder.CheckAsync(list, false, null, default);
        Assert.Single(plan.Missing);
        await folder.InstallAsync(web.Client, Address, plan, null, null, default);

        Assert.Equal("new!", File.ReadAllText(InDownload("materials/a.vmt")));
    }

    [Fact]
    public async Task Files_the_game_ships_are_not_downloaded()
    {
        var web = new Web();
        var list = new SyncList("", [web.Add("maps/a.bsp", "bsp"u8.ToArray(), "")]);
        Directory.CreateDirectory(Path.Combine(_tf, "maps"));
        File.WriteAllText(Path.Combine(_tf, "maps/a.bsp"), "bsp");

        Assert.True((await NewFolder().CheckAsync(list, false, null, default)).Ready);
    }

    [Fact]
    public async Task Files_that_do_not_match_the_list_are_not_kept()
    {
        var web = new Web();
        var good = web.Add("maps/good.bsp", "good"u8.ToArray(), "zst");
        var wrong = web.Add("maps/wrong.bsp", "evil"u8.ToArray(), "zst") with { Sha256 = Hash("real"u8.ToArray()) };
        var larger = web.Add("maps/larger.bsp", new byte[5000], "zst") with { Size = 10 };
        var packedLarger = web.Add("maps/packed.bsp", new byte[5000], "") with { Bytes = 10 };
        var broken = web.Add("maps/broken.bsp", [1, 2, 3], "") with { Pack = "zst" };
        var gone = new SyncFile("maps/gone.bsp", 1, Hash([1]), "", 1);
        web.Bodies["/tf2/maps/broken.bsp.zst"] = [1, 2, 3];
        var plan = new SyncPlan([good, wrong, larger, packedLarger, broken, gone], 6);

        var failed = await NewFolder().InstallAsync(web.Client, Address, plan, null, null, default);

        Assert.Equal(5, failed);
        Assert.Equal(["good.bsp"], Directory.GetFiles(InDownload("maps")).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Connection_errors_are_tried_again_and_counted_once()
    {
        var web = new Web { FailFirst = 2 };
        var file = web.Add("maps/a.bsp", new byte[3000], "");
        var arrived = new Sum();

        Assert.Equal(0, await NewFolder().InstallAsync(web.Client, Address, new SyncPlan([file], 1), arrived, null, default));
        Assert.Equal(3, web.Requests);
        Assert.Equal(file.Bytes, arrived.Total);
    }

    [Fact]
    public async Task A_download_that_stops_moving_is_given_up()
    {
        var web = new Web { Hang = true };
        var file = web.Add("maps/a.bsp", [1], "");
        var folder = new SyncFolder(Path.Combine(_root, "sync.json"), _tf) { StallLimit = TimeSpan.FromMilliseconds(40), RetryDelay = TimeSpan.Zero };

        Assert.Equal(1, await folder.InstallAsync(web.Client, Address, new SyncPlan([file], 1), null, null, default));
        Assert.Equal(3, web.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("zst")]
    [InlineData("bz2")]
    public async Task A_body_that_stops_halfway_is_given_up(string pack)
    {
        var web = new Web { HangHalfway = true };
        var file = web.Add("maps/a.bsp", Noise(300_000), pack);
        var folder = new SyncFolder(Path.Combine(_root, "sync.json"), _tf) { StallLimit = TimeSpan.FromMilliseconds(80), RetryDelay = TimeSpan.Zero };

        Assert.Equal(1, await folder.InstallAsync(web.Client, Address, new SyncPlan([file], 1), null, null, default).WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal(3, web.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("zst")]
    [InlineData("bz2")]
    public async Task Stopping_halfway_through_a_body_counts_as_cancelled(string pack)
    {
        var web = new Web { HangHalfway = true };
        var file = web.Add("maps/a.bsp", Noise(300_000), pack);
        using var stop = new CancellationTokenSource(80);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            NewFolder().InstallAsync(web.Client, Address, new SyncPlan([file], 1), null, null, stop.Token).WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_tf, "download")));
    }

    [Fact]
    public async Task Stopping_leaves_no_partial_files()
    {
        var web = new Web { Hang = true };
        var file = web.Add("maps/a.bsp", [1], "");
        using var stop = new CancellationTokenSource(50);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => NewFolder().InstallAsync(web.Client, Address, new SyncPlan([file], 1), null, null, stop.Token));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(_tf, "download")));
    }

    [Fact]
    public async Task Removing_keeps_files_of_other_servers_and_files_that_changed()
    {
        var web = new Web();
        var mine = web.Add("maps/mine.bsp", "mine"u8.ToArray(), "");
        var shared = web.Add("maps/shared.bsp", "both"u8.ToArray(), "");
        var edited = web.Add("materials/x/edited.vmt", "text"u8.ToArray(), "");
        var folder = NewFolder();
        await folder.InstallAsync(web.Client, Address, new SyncPlan([mine, shared, edited], 3), null, null, default);
        await folder.InstallAsync(web.Client, Other, new SyncPlan([shared], 1), null, null, default);
        File.WriteAllText(InDownload("materials/x/edited.vmt"), "my own text");

        Assert.Equal(4, folder.Remove(Address));

        Assert.False(File.Exists(InDownload("maps/mine.bsp")));
        Assert.True(File.Exists(InDownload("maps/shared.bsp")));
        Assert.Equal("my own text", File.ReadAllText(InDownload("materials/x/edited.vmt")));
        Assert.False(folder.HasInstalled(Address));
        Assert.True(folder.HasInstalled(Other));
    }

    [Fact]
    public async Task Files_that_left_the_list_can_be_removed_alone()
    {
        var web = new Web();
        var stays = web.Add("maps/stays.bsp", "1234"u8.ToArray(), "");
        var leaves = web.Add("maps/leaves.bsp", "123"u8.ToArray(), "");
        var folder = NewFolder();
        await folder.InstallAsync(web.Client, Address, new SyncPlan([stays, leaves], 2), null, null, default);

        Assert.Equal(3, folder.Remove(Address, keep: new SyncList("", [stays])));
        Assert.True(File.Exists(InDownload("maps/stays.bsp")));
    }

    [Fact]
    public void Choices_are_kept_per_server()
    {
        NewFolder().Remember(Address, SyncChoice.Install);

        var folder = NewFolder();
        Assert.Equal(SyncChoice.Install, folder.ChoiceFor(Address));
        Assert.Equal(SyncChoice.Ask, folder.ChoiceFor(Other));
        folder.Remember(Address, SyncChoice.Ask);
        Assert.Equal(SyncChoice.Ask, NewFolder().ChoiceFor(Address));
    }

    [Fact]
    public void The_directory_lists_servers_of_the_game_with_a_usable_address()
    {
        var entries = SyncDirectorySource.Parse("""
            {"servers":[
              {"name":"A","address":"play.example.com:5358","country":"br","app":440},
              {"name":"B","address":"203.0.113.5","country":"Brazil","app":440},
              {"name":"C","address":"play.example.com:99999","app":440},
              {"name":"D","address":"http://example.com/x","app":440},
              {"name":"E","address":"other.example.com","app":243750},
              {"name":"F","app":440}, 3, null
            ]}
            """u8, 440);

        Assert.Equal([new("A", "play.example.com", 5358, "BR"), new("B", "203.0.113.5", 27015, null)], entries);
        Assert.Empty(SyncDirectorySource.Parse("[]"u8, 440));
    }

    private SyncFolder NewFolder() => new(Path.Combine(_root, "sync.json"), _tf) { RetryDelay = TimeSpan.Zero };

    private string InDownload(string path) => Path.Combine(_tf, "download", path);

    private static SyncList Parse(string json) => EternalSync.Parse(Encoding.UTF8.GetBytes(json));

    private static byte[] Noise(int size)
    {
        var data = new byte[size];
        new Random(1).NextBytes(data);
        return data;
    }

    private static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    private sealed class Sum : IProgress<long>
    {
        private long _total;
        public long Total => _total;
        public void Report(long value) => Interlocked.Add(ref _total, value);
    }

    private sealed class Web : HttpMessageHandler
    {
        private int _requests;

        public Dictionary<string, byte[]> Bodies { get; } = [];
        public int FailFirst { get; init; }
        public bool Hang { get; init; }
        public bool HangHalfway { get; init; }
        public int Requests => _requests;
        public HttpClient Client => new(this, disposeHandler: false);

        public SyncFile Add(string path, byte[] data, string pack)
        {
            using var output = new MemoryStream();
            using (Stream packed = pack switch
                   {
                       "zst" => new CompressionStream(output, 3, 0, leaveOpen: true),
                       "bz2" => BZip2Stream.Create(output, CompressionMode.Compress, false, leaveOpen: true),
                       _ => new BufferedStream(new Unclosed(output)),
                   })
                packed.Write(data);
            var body = output.ToArray();
            foreach (var root in new[] { Address, Other })
                Bodies[new Uri(root, Uri.EscapeDataString(path).Replace("%2F", "/") + (pack.Length > 0 ? "." + pack : "")).AbsolutePath] = body;
            return new SyncFile(path, data.Length, Hash(data), pack, body.Length);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var n = Interlocked.Increment(ref _requests);
            if (Hang)
                await Task.Delay(Timeout.Infinite, cancellationToken);
            if (n <= FailFirst)
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            return Bodies.TryGetValue(request.RequestUri!.AbsolutePath, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = HangHalfway ? new StreamContent(new Stuck(body)) : new ByteArrayContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    // Gives half of the data, then blocks like a dead connection until it is closed.
    private sealed class Stuck(byte[] data) : Stream
    {
        private readonly ManualResetEventSlim _closed = new();
        private int _at;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _at; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = Math.Min(count, data.Length / 2 - _at);
            if (n <= 0)
            {
                _closed.Wait();
                throw new ObjectDisposedException(nameof(Stuck));
            }
            Array.Copy(data, _at, buffer, offset, n);
            _at += n;
            return n;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            _closed.Set();
            base.Dispose(disposing);
        }
    }

    private sealed class Unclosed(MemoryStream inner) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
        public override void Write(ReadOnlySpan<byte> buffer) => inner.Write(buffer);
    }
}
