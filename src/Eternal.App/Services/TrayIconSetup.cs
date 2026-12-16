using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;
using Eternal.App.Theming;
using Eternal.Core;
using Eternal.Core.Logging;

namespace Eternal.App.Services;

// Optional tray icon. Linux desktops without a status-notifier host show nothing. Starting the launcher again
// always brings the window back.
internal static class TrayIconSetup
{
    private static (LauncherSettingsStore Store, Action Handler)? s_followed;

    public static TrayIcon? Setup(Application app, Action reveal, ThemeService theme, Action quit)
    {
        try
        {
            var show = new NativeMenuItem("Show Eternal");
            show.Click += (_, _) => reveal();
            var exit = new NativeMenuItem("Quit");
            exit.Click += (_, _) => quit();

            var tray = new TrayIcon
            {
                Icon = theme.Icon ?? new WindowIcon(AssetLoader.Open(new Uri("avares://EternalLauncher/Assets/Logos/app.ico"))),
                ToolTipText = "Eternal TF2 Launcher",
                Menu = new NativeMenu { Items = { show, new NativeMenuItemSeparator(), exit } },
                IsVisible = false,
            };
            tray.Clicked += (_, _) => reveal();
            theme.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ThemeService.Icon) && theme.Icon is { } icon)
                    tray.Icon = icon;
            };
            TrayIcon.SetIcons(app, [tray]);
            return tray;
        }
        catch (Exception ex) when (ex is PlatformNotSupportedException or InvalidOperationException or IOException)
        {
            Log.Info($"No tray icon on this desktop: {ex.Message}");
            return null;
        }
    }

    // Each game's context loads the launcher settings anew, so the tray follows whichever is current.
    public static void Follow(TrayIcon? tray, LauncherSettingsStore launcher)
    {
        if (s_followed is { } old)
        {
            old.Store.Changed -= old.Handler;
            s_followed = null;
        }
        if (tray is null)
            return;
        tray.IsVisible = launcher.Settings.CloseToTray;
        // Settings can change from background work (start-up migration). The tray is a UI object.
        Action handler = () => Dispatcher.UIThread.Post(() => tray.IsVisible = launcher.Settings.CloseToTray);
        launcher.Changed += handler;
        s_followed = (launcher, handler);
    }
}
