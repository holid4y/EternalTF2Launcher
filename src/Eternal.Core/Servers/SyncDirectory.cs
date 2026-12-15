using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Eternal.Core.Servers;

// Eternal Sync servers that the other lists can't reach or leave out: behind a tunnel, or with nobody on.
// docs/sync/servers.json.
public sealed class SyncDirectorySource(HttpClient http, int appId)
{
    public const string Name = "Eternal Sync";
    private const int MaxBytes = 256 * 1024;
    private const int MaxServers = 300;
    private static readonly Uri Address = new("https://www.redeeternal.com.br/sync/servers.json");
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    internal sealed record Entry(string Name, string Host, int Port, string? Country);

    public async IAsyncEnumerable<IReadOnlyList<ListedServer>> ListAsync([EnumeratorCancellation] CancellationToken cancellation = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(Timeout);
        IReadOnlyList<ListedServer> servers;
        try
        {
            using var response = await http.GetAsync(Address, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var entries = Parse(await Http.ReadCappedAsync(response.Content, MaxBytes, limit.Token).ConfigureAwait(false), appId);
            var found = await Task.WhenAll(entries.Select(e => ResolveAsync(e, limit.Token))).ConfigureAwait(false);
            servers = found.OfType<ListedServer>().ToList();
        }
        catch (Exception e) when (e is HttpRequestException or InvalidDataException or IOException or JsonException or InvalidOperationException
            || e is OperationCanceledException && !cancellation.IsCancellationRequested)
        {
            throw new ServerListException("The Eternal Sync list couldn't be read.", e);
        }
        if (servers.Count > 0)
            yield return servers;
    }

    internal static IReadOnlyList<Entry> Parse(ReadOnlySpan<byte> json, int appId)
    {
        using var doc = JsonDocument.Parse(json.ToArray());
        var entries = new List<Entry>();
        if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("servers", out var servers) || servers.ValueKind != JsonValueKind.Array)
            return entries;
        foreach (var item in servers.EnumerateArray().Take(MaxServers))
        {
            if (item.ValueKind != JsonValueKind.Object || Json.Int(item, "app") != appId || Json.Text(item, "address") is not { } address)
                continue;
            var colon = address.LastIndexOf(':');
            var host = colon < 0 ? address : address[..colon];
            var port = ServerAddress.DefaultPort;
            if (Uri.CheckHostName(host) is not (UriHostNameType.Dns or UriHostNameType.IPv4) || (colon >= 0 && !ServerAddress.TryPort(address[(colon + 1)..], out port)))
                continue;
            var country = Json.Text(item, "country");
            entries.Add(new Entry(SourceQuery.Clean(Json.Text(item, "name") ?? ""), host, port,
                country is { Length: 2 } && country.All(char.IsAsciiLetter) ? country.ToUpperInvariant() : null));
        }
        return entries;
    }

    private static async Task<ListedServer?> ResolveAsync(Entry entry, CancellationToken cancellation)
    {
        try
        {
            var found = await Dns.GetHostAddressesAsync(entry.Host, AddressFamily.InterNetwork, cancellation).ConfigureAwait(false);
            return found.Length > 0 && new ServerAddress(found[0], entry.Port) is { IsPublic: true } address
                ? new ListedServer(address, entry.Port, entry.Name, "", 0, 0, entry.Country, null, Name)
                : null;
        }
        catch (SocketException)
        {
            return null;
        }
    }
}
