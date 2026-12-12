namespace Eternal.Core.Servers;

public sealed record QuickplayServer(int Players, int MaxPlayers, int Bots, int Ping, bool Password, bool Fake, string Mode);

// Picks community servers the way TF2's old quickplay did: lively but not full, and close.
public static class Quickplay
{
    public static IReadOnlyList<string> Modes { get; } =
    [
        "Payload", "Control Points", "King of the Hill", "Capture the Flag", "Payload Race",
        "Arena", "Special Delivery", "Player Destruction", "PASS Time", "Mann vs. Machine",
    ];

    // A server about three quarters full has a game going and room for one more.
    private const double IdealFill = 0.75;
    private const int PingCeiling = 250;

    // Joinable right now: answered with a ping, no password, not lying about its players, a slot free.
    public static bool Fits(QuickplayServer server, IReadOnlySet<string> modes, bool noBots) =>
        server.Ping >= 0 && !server.Password && !server.Fake
        && server.MaxPlayers > 0 && server.Players < server.MaxPlayers
        && server.Players - server.Bots > 0
        && (!noBots || server.Bots == 0)
        && (modes.Count == 0 || modes.Contains(server.Mode));

    public static double Score(QuickplayServer server)
    {
        var fill = (double)(server.Players - server.Bots) / server.MaxPlayers;
        var crowd = 1 - Math.Min(1, Math.Abs(fill - IdealFill) / IdealFill);
        var near = 1 - Math.Min(1, (double)server.Ping / PingCeiling);
        return 0.6 * crowd + 0.4 * near;
    }

    public static IReadOnlyList<T> Rank<T>(IEnumerable<T> servers, Func<T, QuickplayServer> describe, IReadOnlySet<string> modes, bool noBots) =>
        servers.Select(s => (Server: s, Info: describe(s)))
            .Where(s => Fits(s.Info, modes, noBots))
            .OrderByDescending(s => Score(s.Info))
            .ThenBy(s => s.Info.Ping)
            .Select(s => s.Server)
            .ToList();
}
