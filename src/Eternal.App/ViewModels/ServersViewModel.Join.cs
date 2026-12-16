using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.Input;
using Eternal.Core.Logging;
using Eternal.Core.Servers;

namespace Eternal.App.ViewModels;

public sealed partial class ServersViewModel
{
    [RelayCommand]
    private async Task JoinAsync(ServerRow? row)
    {
        if ((row ?? Selected) is not { } target)
            return;
        string? password = null;
        if (target.Password && (password = await AskPasswordAsync(target)) is null)
            return;
        if (!await _main.Sync.PrepareAsync(target))
            return;
        await FinishJoinAsync(target, password);
    }

    internal async Task JoinPreparedAsync(ServerRow target)
    {
        string? password = null;
        if (target.Password && (password = await AskPasswordAsync(target)) is null)
            return;
        await FinishJoinAsync(target, password);
    }

    private async Task FinishJoinAsync(ServerRow target, string? password)
    {
        Log.Info($"Joining server {target.Address} on {target.Map}");
        if (await _main.JoinServerAsync(target.Address, target.Name, password))
            _main.Notify($"Joining {target.Name}.");
    }

    private async Task<string?> AskPasswordAsync(ServerRow row)
    {
        var password = await _main.PromptAsync("Server password", $"{row.Name} needs a password.", confirm: "Join", secret: true);
        return string.IsNullOrEmpty(password) ? null : password;
    }

    [RelayCommand]
    private void ToggleFavorite(ServerRow? row)
    {
        if ((row ?? Selected) is not { } target)
            return;
        if (target.Favorite)
            _services.Servers.RemoveFavorite(target.Address);
        else
            _services.Servers.AddFavorite(target.Address, target.Name);
        if (Tab == ServerTab.Favorites)
            Refilter();
    }

    [RelayCommand]
    private async Task CopyAddressAsync()
    {
        if (Selected is { } row)
        {
            await Pickers.CopyAsync(row.AddressText);
            _main.Notify($"Copied {row.AddressText}.");
        }
    }

    [RelayCommand]
    private async Task AddServerAsync()
    {
        var text = await _main.PromptAsync("Add a server", "Its address, like 203.0.113.7:27015, or a host name like tf2.example.com:27015.", confirm: "Add");
        if (string.IsNullOrWhiteSpace(text))
            return;
        var address = await ResolveAsync(text);
        if (address is not { } target)
        {
            await _main.AlertAsync("Couldn't add that server", $"That isn't a server address the launcher can use. {_services.GameInfo.ShortName} servers have an IPv4 address and a port, like 203.0.113.7:27015.");
            return;
        }
        var row = RowFor(target, target.Port);
        var answer = await SourceQuery.InfoAsync(target.EndPoint, TimeSpan.FromSeconds(4));
        if (answer is { } a)
            row.Apply(a.Info, a.Ping);
        else if (!await _main.ConfirmAsync("No answer", $"{target} didn't answer. It may be offline or not a {_services.GameInfo.ShortName} server. Add it anyway?", "Add anyway"))
            return;
        _services.Servers.AddFavorite(target, row.Name);
        Tab = ServerTab.Favorites;
        Selected = row;
    }

    [GeneratedRegex(@"^(?=.{1,253}$)[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?)+$")]
    private static partial Regex HostName();

    internal static async Task<ServerAddress?> ResolveAsync(string text)
    {
        text = text.Trim();
        if (ServerAddress.TryParse(text, out var direct))
            return direct;
        var colon = text.LastIndexOf(':');
        var host = colon < 0 ? text : text[..colon];
        var port = ServerAddress.DefaultPort;
        if ((colon >= 0 && !ServerAddress.TryPort(text[(colon + 1)..], out port)) || !HostName().IsMatch(host))
            return null;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var addresses = await Dns.GetHostAddressesAsync(host, AddressFamily.InterNetwork, timeout.Token);
            return addresses.Select(ip => ServerAddress.From(ip.ToString(), port)).FirstOrDefault(a => a is not null);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or ArgumentException)
        {
            return null;
        }
    }
}
