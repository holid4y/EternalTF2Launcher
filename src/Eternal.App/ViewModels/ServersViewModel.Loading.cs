using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Threading.Channels;
using Avalonia.Threading;
using Eternal.Core;
using Eternal.Core.Games;
using Eternal.Core.Logging;
using Eternal.Core.Servers;

namespace Eternal.App.ViewModels;

public sealed partial class ServersViewModel
{
    private readonly ConcurrentDictionary<ServerAddress, byte> _directory = new();

    private void Load(bool force)
    {
        if (Tab == ServerTab.Internet && !force && DateTime.UtcNow - _lastInternet < MinRefreshGap && _rows.Values.Any(r => r.Listed))
        {
            Refilter();
            return;
        }
        _refresh?.Cancel();
        var cts = _refresh = new CancellationTokenSource();
        Error = null;
        Loading = true;

        List<ServerRow> targets;
        if (Tab == ServerTab.Internet)
        {
            _lastInternet = DateTime.UtcNow;
            foreach (var row in _rows.Values)
                row.Listed = false;
            targets = [];
            _ = RunAsync(cts.Token, ListAsync);
        }
        else
        {
            var entries = Tab == ServerTab.Favorites ? _services.Servers.Favorites() : _services.Servers.Recent();
            targets = entries.Select(e =>
            {
                var row = RowFor(e.Address, e.Address.Port);
                if (!row.Answered && e.Name.Length > 0)
                    row.Name = e.Name;
                row.LastPlayed = e.At;
                return row;
            }).ToList();
            _ = RunAsync(cts.Token, (writer, token) => ProduceAsync(targets, writer, token));
        }
        MarkFavorites();
        Refilter();
    }

    private static async Task ProduceAsync(IEnumerable<ServerRow> rows, ChannelWriter<ServerRow> writer, CancellationToken cancellation)
    {
        foreach (var row in rows)
            await writer.WriteAsync(row, cancellation).ConfigureAwait(false);
    }

    private async Task RunAsync(CancellationToken cancellation, Func<ChannelWriter<ServerRow>, CancellationToken, Task> produce)
    {
        var channel = Channel.CreateUnbounded<ServerRow>(new UnboundedChannelOptions { SingleReader = false, SingleWriter = false });
        var seen = new ConcurrentDictionary<ServerAddress, byte>();
        var missed = new ConcurrentBag<ServerRow>();
        var producer = Task.Run(async () =>
        {
            try
            {
                await produce(channel.Writer, cancellation).ConfigureAwait(false);
            }
            finally
            {
                channel.Writer.TryComplete();
            }
        }, cancellation);

        try
        {
            await System.Threading.Tasks.Parallel.ForEachAsync(channel.Reader.ReadAllAsync(cancellation),
                new ParallelOptions { MaxDegreeOfParallelism = Parallel, CancellationToken = cancellation },
                async (row, token) =>
                {
                    if (seen.TryAdd(row.Address, 0) && !await ProbeAsync(row, token).ConfigureAwait(false) && _directory.ContainsKey(row.Address))
                        missed.Add(row);
                }).ConfigureAwait(false);
            // Asking hundreds of servers at once can drown out a home router, and a lost answer here hides the badge.
            for (var round = 0; round < 3 && !missed.IsEmpty; round++)
            {
                await Task.Delay(1000, cancellation).ConfigureAwait(false);
                var again = missed.ToArray();
                missed.Clear();
                foreach (var row in again)
                    if (!await ProbeAsync(row, cancellation).ConfigureAwait(false))
                        missed.Add(row);
            }
            await producer.ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return;
        }
        _updates.Enqueue(() =>
        {
            if (cancellation.IsCancellationRequested)
                return;
            Loading = false;
            DetectRegion();
            _dirty = true;
        });
    }

    private async Task ListAsync(ChannelWriter<ServerRow> writer, CancellationToken cancellation)
    {
        var country = UserCountry();
        var errors = new ConcurrentBag<string>();
        var game = _services.GameInfo;
        var sources = new List<Task>
        {
            ReadAsync(new GameMonitoringSource(Http.NoRedirects, game.AppId).ListAsync(country, 8, cancellation), writer, errors, cancellation),
            ReadAsync(new SyncDirectorySource(Http.NoRedirects, game.AppId).ListAsync(cancellation), writer, [], cancellation),
        };
        if (game == GameCatalog.Tf2)
            sources.Add(ReadAsync(new MasterServerSource().ListAsync(250, cancellation), writer, errors, cancellation));
        if (game == GameCatalog.Tf2 && _services.Launcher.Settings.TeamworkKey is { } key)
            sources.Add(ReadAsync(new TeamworkSource(Http.NoRedirects, key).ListAsync(cancellation), writer, errors, cancellation));
        foreach (var favorite in _services.Servers.Favorites())
            await writer.WriteAsync(OnUi(() => RowFor(favorite.Address, favorite.Address.Port)), cancellation).ConfigureAwait(false);
        await Task.WhenAll(sources).ConfigureAwait(false);
        Log.Info($"Server list: {_rows.Count} known servers, {errors.Count} source(s) failed");
        if (!errors.IsEmpty)
            _updates.Enqueue(() => Error = string.Join(" ", errors.Distinct()));
    }

    private static string? UserCountry()
    {
        try
        {
            return CultureInfo.CurrentCulture.IsNeutralCulture || CultureInfo.CurrentCulture.Name.Length == 0
                ? null
                : new RegionInfo(CultureInfo.CurrentCulture.Name).TwoLetterISORegionName;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private async Task ReadAsync(IAsyncEnumerable<IReadOnlyList<ListedServer>> pages, ChannelWriter<ServerRow> writer, ConcurrentBag<string> errors, CancellationToken cancellation)
    {
        try
        {
            await foreach (var page in pages.WithCancellation(cancellation).ConfigureAwait(false))
            {
                var rows = OnUi(() =>
                {
                    _dirty = true;
                    return page.Select(listed =>
                    {
                        var row = RowFor(listed.Address, listed.QueryPort);
                        row.Apply(listed);
                        if (listed.Source == SyncDirectorySource.Name)
                            _directory.TryAdd(listed.Address, 0);
                        return row;
                    }).ToList();
                });
                foreach (var row in rows)
                    await writer.WriteAsync(row, cancellation).ConfigureAwait(false);
            }
        }
        catch (ServerListException ex)
        {
            Log.Info($"Server list: {ex.Message}");
            errors.Add(ex.Message);
        }
    }

    private static T OnUi<T>(Func<T> work) => Dispatcher.UIThread.Invoke(work);

    private async Task<bool> ProbeAsync(ServerRow row, CancellationToken cancellation)
    {
        var endpoint = new IPEndPoint(row.Address.Ip, row.QueryPort);
        var answer = await SourceQuery.InfoAsync(endpoint, QueryTimeout, cancellation).ConfigureAwait(false)
                     ?? await SourceQuery.InfoAsync(endpoint, QueryTimeout, cancellation).ConfigureAwait(false);
        if (answer is not { } a)
        {
            _updates.Enqueue(row.NoAnswer);
            return false;
        }
        var fake = false;
        if (a.Info.Players >= 4)
        {
            var players = await SourceQuery.PlayersAsync(endpoint, QueryTimeout, cancellation).ConfigureAwait(false);
            fake = ServerChecks.LooksFake(a.Info.Players, players);
        }
        _updates.Enqueue(() =>
        {
            row.Apply(a.Info, a.Ping);
            row.Fake = fake;
            row.RelayFloor = Eternal.Core.Servers.Regions.IsRelayed(DetectedRegion, row.Region, a.Ping)
                ? Eternal.Core.Servers.Regions.MinimumPing(DetectedRegion, row.Region)
                : 0;
            _services.Servers.Rename(row.Address, row.Name);
        });
        return true;
    }

    private ServerRow RowFor(ServerAddress address, int queryPort)
    {
        if (!_rows.TryGetValue(address, out var row))
            _rows[address] = row = new ServerRow(address, queryPort);
        return row;
    }

    private void Flush()
    {
        var any = false;
        while (_updates.TryDequeue(out var update))
        {
            update();
            any = true;
        }
        if (any || _dirty)
        {
            _dirty = false;
            Refilter();
        }
    }
}
