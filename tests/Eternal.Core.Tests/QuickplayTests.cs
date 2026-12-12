using Eternal.Core.Servers;
using Xunit;

namespace Eternal.Core.Tests;

public sealed class QuickplayTests
{
    private static readonly IReadOnlySet<string> AnyMode = new HashSet<string>();

    private static QuickplayServer Server(int players = 18, int max = 24, int bots = 0, int ping = 40, bool password = false, bool fake = false, string mode = "Payload") =>
        new(players, max, bots, ping, password, fake, mode);

    [Fact]
    public void Servers_nobody_can_join_or_play_on_are_left_out()
    {
        Assert.True(Quickplay.Fits(Server(), AnyMode, noBots: false));
        Assert.False(Quickplay.Fits(Server(players: 24), AnyMode, false));
        Assert.False(Quickplay.Fits(Server(players: 0), AnyMode, false));
        Assert.False(Quickplay.Fits(Server(players: 6, bots: 6), AnyMode, false));
        Assert.False(Quickplay.Fits(Server(ping: -1), AnyMode, false));
        Assert.False(Quickplay.Fits(Server(password: true), AnyMode, false));
        Assert.False(Quickplay.Fits(Server(fake: true), AnyMode, false));
        Assert.False(Quickplay.Fits(Server(max: 0), AnyMode, false));
        Assert.False(Quickplay.Fits(Server(bots: 2), AnyMode, noBots: true));
        Assert.False(Quickplay.Fits(Server(mode: "Trading"), new HashSet<string> { "Payload" }, false));
    }

    [Fact]
    public void A_lively_server_nearby_beats_an_empty_or_far_one()
    {
        var servers = new Dictionary<string, QuickplayServer>
        {
            ["almost empty"] = Server(players: 2),
            ["lively"] = Server(players: 18),
            ["lively but far"] = Server(players: 18, ping: 220),
            ["nearly full"] = Server(players: 23, ping: 30),
        };

        var ranked = Quickplay.Rank(servers.Keys, k => servers[k], AnyMode, noBots: false);

        Assert.Equal(["lively", "nearly full", "lively but far", "almost empty"], ranked);
    }

    [Fact]
    public void Bots_do_not_count_as_a_crowd()
    {
        Assert.True(Quickplay.Score(Server(players: 18)) > Quickplay.Score(Server(players: 18, bots: 14)));
    }
}
