using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.Core.Servers;

namespace Eternal.App.ViewModels;

public sealed partial class QuickplayMode(string name) : ObservableObject
{
    public string Name { get; } = name;

    [ObservableProperty] private bool _on;
}

public sealed partial class QuickplayViewModel : ObservableObject
{
    private readonly ServersViewModel _servers;
    private readonly MainViewModel _main;
    private IReadOnlyList<ServerRow> _ranked = [];
    private int _next;

    public QuickplayViewModel(ServersViewModel servers, MainViewModel main)
    {
        _servers = servers;
        _main = main;
        Modes = Quickplay.Modes.Select(m => new QuickplayMode(m)).ToArray();
    }

    public IReadOnlyList<QuickplayMode> Modes { get; }

    [ObservableProperty] private bool _noBots;
    [ObservableProperty] private string _status = "Select game modes (leave none checked for any). Filters below also apply.";
    [ObservableProperty] private ServerRow? _picked;
    [ObservableProperty] private bool _canRoll;

    [RelayCommand]
    private async Task PlayAsync()
    {
        if (_servers.Loading)
        {
            Status = "The server list is still loading. Try again in a moment.";
            return;
        }
        var modes = Modes.Where(m => m.On).Select(m => m.Name).ToHashSet(StringComparer.Ordinal);
        _ranked = Quickplay.Rank(_servers.Visible, r => new QuickplayServer(r.Players, r.MaxPlayers, r.Bots, r.EffectivePing, r.Password, r.Fake, r.Mode), modes, NoBots);
        _next = 0;
        await JoinNextAsync();
    }

    [RelayCommand]
    private async Task RollAsync() => await JoinNextAsync();

    private async Task JoinNextAsync()
    {
        if (_next >= _ranked.Count)
        {
            Picked = null;
            CanRoll = false;
            Status = _ranked.Count == 0
                ? "No listed server fits. Pick more modes, allow bots, or widen the filters below."
                : "That was the last server that fits. Refresh the list for new ones.";
            return;
        }
        var row = Picked = _ranked[_next++];
        CanRoll = _next < _ranked.Count;
        Status = $"{row.MapName}, {row.PlayersText} players, {row.PingText} ms";
        if (await _main.Sync.PrepareAsync(row))
            await _main.JoinServerAsync(row.Address, row.Name, null);
    }
}
