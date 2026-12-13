using CommunityToolkit.Mvvm.Input;
using Eternal.Core.Logging;
using Eternal.Core.Mods;
using Eternal.Core.Settings;
using Eternal.Core.Steam;

namespace Eternal.App.ViewModels;

public sealed partial class MainViewModel
{
    public async Task<bool> JoinServerAsync(Eternal.Core.Servers.ServerAddress address, string name, string? password)
    {
        if (password is not null && !Eternal.Core.Servers.ServerJoin.IsSafePassword(password))
        {
            await AlertAsync("Can't use that password", Eternal.Core.Servers.ServerJoin.PasswordRules);
            return false;
        }
        if (_services.GameRunning)
        {
            if (!Eternal.Core.Servers.ServerJoin.ConnectRunningGame(address, password))
            {
                Notify("Steam didn't take the connect request. Is Steam running?", isError: true);
                return false;
            }
        }
        else
        {
            if (PlayState == PlayState.Unavailable)
            {
                Navigate("launcher");
                return false;
            }
            if (!await LaunchAsync(Eternal.Core.Servers.ServerJoin.LaunchArguments(address, password)))
                return false;
        }
        _services.Servers.Played(address, name);
        return true;
    }

    private async Task<bool> LaunchAsync(IReadOnlyList<string> extra)
    {
        if (PlayState == PlayState.Unavailable)
        {
            Navigate("launcher");
            return false;
        }
        if (_launch is not null || PlayState == PlayState.Running)
            return false;

        _launch = new CancellationTokenSource();
        OnPropertyChanged(nameof(CanPlay));
        try
        {
            PlayState = PlayState.Preparing;
            PlayLabel = "PREPARING";

            var saved = await _services.Game.FlushAsync();
            if (!saved.Autoexec.Applied && saved.Autoexec.Status != AutoexecStatus.NoGameFolder)
                Notify($"Your settings couldn't be written to autoexec.cfg: {saved.Autoexec.Error}", isError: true);

            var admission = await _services.Preload.AdmitLaunchAsync(allowStale: false, _launch.Token);
            if (!admission.Allowed)
            {
                if (admission.AlreadyStarting)
                    return false;
                var anyway = await ConfirmAsync("Mods aren't ready",
                    $"{admission.Problem}\n\nLaunch anyway? {Short} will start without your latest mod changes.",
                    "Launch anyway", "Cancel");
                if (!anyway)
                    return false;
                admission = await _services.Preload.AdmitLaunchAsync(allowStale: true, _launch.Token);
                if (!admission.Allowed)
                    return false;
            }

            try
            {
                PlayState = PlayState.Starting;
                PlayLabel = "STARTING";
                var arguments = LaunchOptions.Build(_services.Game.Settings, admission.PreloadInstalled).Concat(extra).ToList();
                GameLauncher.Launch(SteamLocator.FindRoot(), _services.GameInfo, arguments);
                if (_services.Launcher.Settings.MinimizeOnLaunch)
                    MinimizeRequested?.Invoke();

                var deadline = DateTime.UtcNow.AddMinutes(2);
                while (!_services.GameRunning && DateTime.UtcNow < deadline)
                    await Task.Delay(1000, _launch.Token);
                if (_services.GameRunning)
                    _launchedAt = DateTimeOffset.Now;
                else
                    Notify($"Steam hasn't started {Short} after two minutes. Check the Steam window for a prompt or an update.", isError: true);
                return true;
            }
            finally
            {
                _services.Preload.CompleteLaunch();
            }
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            Log.Error("Launch failed", ex);
            await AlertAsync($"Couldn't start {Short}", ex.Message);
            return false;
        }
        finally
        {
            _launch.Dispose();
            _launch = null;
            RefreshDock();
        }
    }

    [RelayCommand]
    private void CancelLaunch() => _launch?.Cancel();

    public event Action? MinimizeRequested;

    private void WatchGame()
    {
        var running = _services.GameRunning;
        if (_launch is null && (running != (PlayState == PlayState.Running)))
            RefreshDock();

        if (!running && _launchedAt is { } started && DateTimeOffset.Now - started < TimeSpan.FromSeconds(40) && PlayState != PlayState.Starting && _launch is null)
        {
            _launchedAt = null;
            var record = _services.Preload.Record;
            if (record.Installed)
                Notify(EarlyExitNotice(DateTimeOffset.Now - started, record), isError: true);
        }
        else if (running && _launchedAt is not null && DateTimeOffset.Now - _launchedAt > TimeSpan.FromSeconds(40))
        {
            _launchedAt = null;
        }
    }

    private string EarlyExitNotice(TimeSpan after, PreloadRecord record)
    {
        var mods = record.Addons.Concat(record.Particles).ToList();
        var names = string.Join(", ", mods.Take(3)) + (mods.Count > 3 ? $" and {mods.Count - 3} more" : "");
        var warnings = record.Warnings.Count switch
        {
            0 => "",
            1 => " Its last build reported a warning, shown on the Mods tab.",
            var n => $" Its last build reported {n} warnings, shown on the Mods tab.",
        };
        return $"{Short} closed {Math.Round(after.TotalSeconds)} s after starting, with {mods.Count} mod{(mods.Count == 1 ? "" : "s")} applied ({names})."
            + warnings + $" To find out whether the mods are the cause, use Restore vanilla and start {Short} again.";
    }
}
