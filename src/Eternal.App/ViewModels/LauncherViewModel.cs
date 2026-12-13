using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.App.Services;
using Eternal.App.Theming;
using Eternal.Core;
using Eternal.Core.Inventory;
using Eternal.Core.Logging;
using Eternal.Core.Platform;
using Eternal.Core.Steam;

namespace Eternal.App.ViewModels;

public sealed partial class TabPreferenceViewModel(string id, string title, bool visible, bool locked, Action changed) : ObservableObject
{
    public string Id { get; } = id;
    public string Title { get; } = title;
    public bool Locked { get; } = locked;
    public bool CanHide => !Locked;

    [ObservableProperty] private bool _visible = visible;

    partial void OnVisibleChanged(bool value) => changed();
}

public sealed partial class RotateChoice(int minutes, bool on) : ObservableObject
{
    public int Minutes { get; } = minutes;
    public string Label { get; } = minutes == 60 ? "1 h" : $"{minutes} min";

    [ObservableProperty] private bool _on = on;
}

public sealed record ThemeChoice(Theme Theme)
{
    public string Name => Theme.Name;
    public IBrush Ground { get; } = new SolidColorBrush(Theme.Ground);
    public IBrush Surface { get; } = new SolidColorBrush(Theme.Raised);
    public IBrush Accent { get; } = new SolidColorBrush(Theme.Accent);
    public IBrush Ink { get; } = new SolidColorBrush(Theme.Ink);
}

public sealed partial class LauncherViewModel : PageViewModel
{
    private readonly AppServices _services;
    private readonly MainViewModel _main;
    private readonly ThemeService _theme;
    private bool _loading = true;

    public LauncherViewModel(AppServices services, MainViewModel main, ThemeService theme)
    {
        _services = services;
        _main = main;
        _theme = theme;
        Maintenance = new MaintenanceViewModel(services, main);
        Look = new CustomLookViewModel(services, main, theme, ReloadTheme);
        var s = services.Launcher.Settings;

        Themes = Theme.All.Select(t => new ThemeChoice(t)).ToArray();
        _selectedTheme = Themes.FirstOrDefault(t => t.Theme.Id == Theme.Find(s.Game.ThemeId).Id) ?? Themes[0];
        _accent = s.Game.AccentOverride is { } hex && Color.TryParse(hex, out var c) ? c : _selectedTheme.Theme.Accent;
        _hasCustomAccent = s.Game.AccentOverride is not null;
        _backgroundImage = s.BackgroundImage;
        _backgroundMode = s.Background;
        _rotateMinutes = s.BackgroundRotateMinutes;
        RotateChoices = new[] { 1, 5, 15, 60 }.Select(m => new RotateChoice(m, m == s.BackgroundRotateMinutes)).ToArray();
        _backgroundDim = s.BackgroundDim;
        _backgroundBlur = s.BackgroundBlur;
        _uiScale = s.UiScale;
        _compact = s.Density == UiDensity.Compact;
        _minimizeOnLaunch = s.MinimizeOnLaunch;
        _closeToTray = s.CloseToTray;
        _checkForUpdates = s.CheckForUpdates;
        _autoUpdate = s.AutoUpdate;
        _manageAutoexec = s.Game.ManageAutoexec;
        _currency = s.Currency;
        _logLevel = s.LogLevel;
        _clearLogsOnStart = s.ClearLogsOnStart;
        _startTab = s.StartTab;
        foreach (var tab in s.NormalizedTabs())
            Tabs.Add(new TabPreferenceViewModel(tab.Id, MainViewModel.TitleOf(tab.Id), tab.Visible, tab.Id == "launcher", SaveTabs));
        services.Runtime.StatusChanged += _ => Avalonia.Threading.Dispatcher.UIThread.Post(() => OnPropertyChanged(nameof(EngineSummary)));
        _loading = false;
    }

    public IReadOnlyList<ThemeChoice> Themes { get; }
    public ObservableCollection<TabPreferenceViewModel> Tabs { get; } = [];
    public string[] Currencies { get; } = [.. PriceService.SteamCurrencies.Keys];
    public string[] LogLevels { get; } = ["Debug", "Info", "Warning", "Error"];
    public string[] StartTabs { get; } = ["home", "servers", "mods", "backpack", "screenshots", "config"];
    public IReadOnlyList<RotateChoice> RotateChoices { get; }

    public bool BackgroundIsRandom => BackgroundMode == BackgroundMode.Screenshots;
    public bool BackgroundIsRotating => BackgroundMode == BackgroundMode.Rotate;
    public bool BackgroundIsOne => BackgroundMode == BackgroundMode.Screenshot;
    public bool BackgroundIsPicture => BackgroundMode == BackgroundMode.Picture;
    public bool BackgroundIsPlain => BackgroundMode == BackgroundMode.None;
    public bool HasBackground => BackgroundMode != BackgroundMode.None;
    public bool CanCycleScreenshots => BackgroundMode is BackgroundMode.Screenshots or BackgroundMode.Rotate && _theme.Screenshots.Count > 1;
    public string DimText => $"{BackgroundDim * 100:0}%";
    public string BlurText => BackgroundBlur < 0.5 ? "Off" : $"{BackgroundBlur:0}";

    public string BackgroundNote
    {
        get
        {
            var shots = _theme.Screenshots.Count;
            var library = shots == 1 ? "your 1 TF2 screenshot" : $"your {shots} TF2 screenshots";
            return BackgroundMode switch
            {
                BackgroundMode.None => "Theme color",
                BackgroundMode.Picture when BackgroundImage is { } file => Path.GetFileName(file),
                BackgroundMode.Picture => "No image picked",
                BackgroundMode.Screenshot when _services.Launcher.Settings.BackgroundScreenshot is { } shot => Path.GetFileName(shot),
                BackgroundMode.Screenshot => "No screenshot picked. Use Set as background in Screenshots",
                _ when shots == 0 => "No TF2 screenshots yet (F12 in game)",
                BackgroundMode.Rotate => $"Slideshow of {library}",
                _ => $"Random pick from {library} on start",
            };
        }
    }

    [ObservableProperty] private ThemeChoice _selectedTheme;
    [ObservableProperty] private Color _accent;
    [ObservableProperty] private bool _hasCustomAccent;
    [ObservableProperty] private string? _backgroundImage;
    [ObservableProperty] private BackgroundMode _backgroundMode;
    [ObservableProperty] private int _rotateMinutes;
    [ObservableProperty] private double _backgroundDim;
    [ObservableProperty] private double _backgroundBlur;
    [ObservableProperty] private double _uiScale;
    [ObservableProperty] private bool _compact;
    [ObservableProperty] private bool _minimizeOnLaunch;
    [ObservableProperty] private bool _closeToTray;
    [ObservableProperty] private bool _checkForUpdates;
    [ObservableProperty] private bool _autoUpdate;
    [ObservableProperty] private bool _manageAutoexec;

    public UpdateViewModel Updates => _main.Updates;
    public MaintenanceViewModel Maintenance { get; }
    public CustomLookViewModel Look { get; }
    [ObservableProperty] private string _currency;
    [ObservableProperty] private string _logLevel;
    [ObservableProperty] private bool _clearLogsOnStart;
    [ObservableProperty] private string _startTab;

    [ObservableProperty] private string _teamworkKeyInput = "";
    [ObservableProperty] private string _steamKeyInput = "";

    public bool HasTeamworkKey => _services.Launcher.Settings.TeamworkKey is not null;
    public bool HasSteamKey => _services.Launcher.Settings.SteamApiKey is not null;
    public string TeamworkKeyHint => Hint(_services.Launcher.Settings.TeamworkKey);
    public string SteamKeyHint => Hint(_services.Launcher.Settings.SteamApiKey);

    private static string Hint(string? key) => key is { Length: > 4 } ? $"Saved, ends in {key[^4..]}" : "Paste the key here";

    [RelayCommand]
    private async Task SaveTeamworkKeyAsync()
    {
        var key = TeamworkKeyInput.Trim();
        if (!Eternal.Core.Servers.TeamworkSource.IsValidKey(key))
        {
            await _main.AlertAsync("That isn't a teamwork.tf key", "teamwork.tf keys are letters and numbers only, usually 32 of them. Copy it again from your teamwork.tf settings.");
            return;
        }
        _services.Launcher.Update(s => s.TeamworkKey = key);
        TeamworkKeyInput = "";
        KeysChanged();
        _main.Notify("teamwork.tf key saved. Refresh Servers to see its lists.");
    }

    [RelayCommand]
    private void RemoveTeamworkKey()
    {
        _services.Launcher.Update(s => s.TeamworkKey = null);
        KeysChanged();
    }

    [RelayCommand]
    private async Task SaveSteamKeyAsync()
    {
        var key = SteamKeyInput.Trim();
        if (!Eternal.Core.Inventory.DecalLookup.IsValidKey(key))
        {
            await _main.AlertAsync("That isn't a Steam Web API key", "Steam's keys are 32 characters of 0-9 and A-F. Copy it again from steamcommunity.com/dev/apikey.");
            return;
        }
        _services.Launcher.Update(s => s.SteamApiKey = key.ToUpperInvariant());
        SteamKeyInput = "";
        KeysChanged();
        _main.Notify("Steam Web API key saved. Refresh the Backpack to see decals.");
    }

    [RelayCommand]
    private void RemoveSteamKey()
    {
        _services.Launcher.Update(s => s.SteamApiKey = null);
        KeysChanged();
    }

    private void KeysChanged()
    {
        foreach (var name in new[] { nameof(HasTeamworkKey), nameof(HasSteamKey), nameof(TeamworkKeyHint), nameof(SteamKeyHint) })
            OnPropertyChanged(name);
    }

    [RelayCommand]
    private static void OpenTeamwork() => Shell.OpenUrl("https://teamwork.tf/settings");

    [RelayCommand]
    private static void OpenSteamKeyPage() => Shell.OpenUrl("https://steamcommunity.com/dev/apikey");

    public string TfPath => _services.TfPath ?? "Not set";
    public bool TfValid => SteamLocator.IsTf2Folder(_services.TfPath);
    private Eternal.Core.Games.GameDefinition Game => _services.GameInfo;
    public string TfStatus => TfValid ? $"{Game.ShortName} found." : $"This doesn't look like {Game.ShortName}'s {Game.ModDir} folder (gameinfo.txt is missing).";
    public string FolderLabel => $"{Game.ShortName} folder (the {Game.ModDir} folder inside {Game.InstallDir})";
    public string ReviewLabel => $"Go through what's in my {Game.ShortName} folder";
    public bool ManagesGameFiles => Game.Has(Eternal.Core.Games.GameFeatures.Mods) || Game.Has(Eternal.Core.Games.GameFeatures.Settings);
    public string Account => SteamLocator.ActiveAccount() is { } a ? $"{a.PersonaName ?? "Steam account"} ({a.SteamId64})" : "No Steam account found";
    public string ScaleText => $"{UiScale * 100:0}%";
    public bool TraySupported => OperatingSystem.IsWindows();
    public string TrayNote => OperatingSystem.IsWindows() ? "" : "Needs a system tray (KDE, Cinnamon, or GNOME with the AppIndicator extension). Starting the launcher again always shows the window.";
    public string Version => _main.Version;

    public string EngineSummary
    {
        get
        {
            var s = _services.Runtime.Status;
            var parts = new List<string> { s.Message.TrimEnd('.') };
            if (s.UpstreamVersion is not null)
                parts.Add($"casual-pre-loader {s.UpstreamVersion}" + (s.UpstreamCommit is { Length: >= 7 } c ? $" ({c[..7]})" : ""));
            if (s.PythonVersion is not null && _services.Runtime.FrozenExecutable is null)
                parts.Add($"Python {s.PythonVersion}");
            if (s.WineAvailable is { } wine)
                parts.Add(wine ? "Wine found" : "Wine not installed (QuickPrecache off)");
            return string.Join(" · ", parts);
        }
    }

    private void Save(Action<LauncherSettings> change, bool restyle = false)
    {
        if (_loading)
            return;
        _services.Launcher.Update(change);
        if (restyle)
            _theme.Apply(_services.Launcher.Settings);
    }

    partial void OnSelectedThemeChanged(ThemeChoice value)
    {
        if (!HasCustomAccent)
            Accent = value.Theme.Accent;
        if (_loading)
            return;
        Save(s =>
        {
            s.Game.ThemeId = value.Theme.Id;
            s.Game.GroundOverride = s.Game.SurfaceOverride = s.Game.InkOverride = null;
        }, restyle: true);
        Look.Load();
    }

    private void ReloadTheme()
    {
        _loading = true;
        var s = _services.Launcher.Settings;
        SelectedTheme = Themes.FirstOrDefault(t => t.Theme.Id == Theme.Find(s.Game.ThemeId).Id) ?? Themes[0];
        HasCustomAccent = s.Game.AccentOverride is not null;
        Accent = s.Game.AccentOverride is { } hex && Color.TryParse(hex, out var c) ? c : SelectedTheme.Theme.Accent;
        _loading = false;
    }

    partial void OnAccentChanged(Color value)
    {
        if (_loading || value == SelectedTheme.Theme.Accent && !HasCustomAccent)
            return;
        HasCustomAccent = value != SelectedTheme.Theme.Accent;
        Save(s => s.Game.AccentOverride = HasCustomAccent ? value.ToString() : null, restyle: true);
    }

    [RelayCommand]
    private void ResetAccent()
    {
        HasCustomAccent = false;
        Accent = SelectedTheme.Theme.Accent;
        Save(s => s.Game.AccentOverride = null, restyle: true);
    }

    partial void OnBackgroundModeChanged(BackgroundMode value)
    {
        foreach (var name in new[] { nameof(BackgroundIsRandom), nameof(BackgroundIsRotating), nameof(BackgroundIsOne), nameof(BackgroundIsPicture),
                     nameof(BackgroundIsPlain), nameof(HasBackground), nameof(CanCycleScreenshots), nameof(BackgroundNote) })
            OnPropertyChanged(name);
        Save(s => s.Background = value, restyle: true);
    }

    [RelayCommand]
    private void SetBackgroundMode(BackgroundMode mode) => BackgroundMode = mode;

    partial void OnRotateMinutesChanged(int value)
    {
        foreach (var choice in RotateChoices)
            choice.On = choice.Minutes == value;
        Save(s => s.BackgroundRotateMinutes = value, restyle: true);
    }

    [RelayCommand]
    private void SetRotateMinutes(RotateChoice choice) => RotateMinutes = choice.Minutes;

    [RelayCommand]
    private void PickScreenshot() => _main.Navigate("screenshots");

    [RelayCommand]
    private void NextScreenshot() => _theme.NextScreenshot(_services.Launcher.Settings);

    partial void OnBackgroundDimChanged(double value)
    {
        OnPropertyChanged(nameof(DimText));
        Save(s => s.BackgroundDim = value, restyle: true);
    }

    partial void OnBackgroundBlurChanged(double value)
    {
        OnPropertyChanged(nameof(BlurText));
        Save(s => s.BackgroundBlur = value, restyle: true);
    }
    partial void OnUiScaleChanged(double value)
    {
        OnPropertyChanged(nameof(ScaleText));
        Save(s => s.UiScale = value, restyle: true);
    }
    partial void OnCompactChanged(bool value) => Save(s => s.Density = value ? UiDensity.Compact : UiDensity.Comfortable, restyle: true);
    partial void OnMinimizeOnLaunchChanged(bool value) => Save(s => s.MinimizeOnLaunch = value);
    partial void OnCloseToTrayChanged(bool value) => Save(s => s.CloseToTray = value);
    partial void OnCheckForUpdatesChanged(bool value)
    {
        Save(s => s.CheckForUpdates = value);
        _main.Updates.SettingsChanged();
    }

    partial void OnAutoUpdateChanged(bool value)
    {
        Save(s => s.AutoUpdate = value);
        _main.Updates.SettingsChanged();
    }
    partial void OnManageAutoexecChanged(bool value)
    {
        Save(s => s.Game.ManageAutoexec = value);
        if (!_loading && value)
            _ = _services.Game.ReapplyAsync();
    }

    partial void OnCurrencyChanged(string value) => Save(s => s.Currency = value);
    partial void OnClearLogsOnStartChanged(bool value) => Save(s => s.ClearLogsOnStart = value);
    partial void OnStartTabChanged(string value) => Save(s => s.StartTab = value);

    partial void OnLogLevelChanged(string value)
    {
        if (Enum.TryParse<LogLevel>(value, out var level))
            Log.MinimumLevel = level;
        Save(s => s.LogLevel = value);
    }

    [RelayCommand]
    private async Task ChooseBackgroundAsync()
    {
        var files = await Pickers.OpenFilesAsync("Background picture", false, "Images", "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp");
        if (files.Count == 0)
            return;
        BackgroundImage = files[0];
        Save(s => s.BackgroundImage = files[0], restyle: true);
        BackgroundMode = BackgroundMode.Picture;
        OnPropertyChanged(nameof(BackgroundNote));
    }

    [RelayCommand]
    private async Task BrowseTf2Async()
    {
        var folder = await Pickers.OpenFolderAsync($"Select {Game.ShortName}'s {Game.ModDir} folder", _services.TfPath);
        if (folder is null)
            return;
        if (!SteamLocator.IsTf2Folder(folder) && SteamLocator.IsTf2Folder(Path.Combine(folder, Game.ModDir)))
            folder = Path.Combine(folder, Game.ModDir);
        await SetTf2Async(folder);
    }

    [RelayCommand]
    private async Task DetectTf2Async()
    {
        if (SteamLocator.FindGame(Game) is { } found)
            await SetTf2Async(found);
        else
            await _main.AlertAsync($"{Game.ShortName} not found", $"Steam's libraries don't contain {Game.Name}. Pick the {Game.ModDir} folder by hand.");
    }

    private async Task SetTf2Async(string folder)
    {
        Log.Info($"{Game.ShortName} folder set to {folder}");
        _services.Launcher.Update(s => s.Game.Path = folder);
        _services.RefreshObserved();
        OnPropertyChanged(nameof(TfPath));
        OnPropertyChanged(nameof(TfValid));
        OnPropertyChanged(nameof(TfStatus));
        await _main.ReviewGameFolderIfPendingAsync();
        await _services.Game.ReapplyAsync();
        _services.Preload.RequestBuild();
    }

    private void SaveTabs()
    {
        Save(s => s.Tabs = Tabs.Select(t => new TabPreference { Id = t.Id, Visible = t.Visible || t.Locked }).ToList());
    }

    [RelayCommand]
    private void MoveTabUp(TabPreferenceViewModel? tab)
    {
        if (tab is null || Tabs.IndexOf(tab) is var i && i <= 0)
            return;
        Tabs.Move(i, i - 1);
        SaveTabs();
    }

    [RelayCommand]
    private void MoveTabDown(TabPreferenceViewModel? tab)
    {
        if (tab is null || Tabs.IndexOf(tab) is var i && (i < 0 || i >= Tabs.Count - 1))
            return;
        Tabs.Move(i, i + 1);
        SaveTabs();
    }

    [RelayCommand]
    private async Task ChoosePythonAsync()
    {
        var files = await Pickers.OpenFilesAsync("Python interpreter", false, "Python", OperatingSystem.IsWindows() ? "python*.exe" : "python*");
        if (files.Count == 0)
            return;
        Save(s => s.PythonOverride = files[0]);
        await _services.StartAsync();
    }

    [RelayCommand]
    private Task RecheckEngine() => _services.StartAsync();

    public string LogsPath => _services.Paths.LogsDir;

    public MainViewModel Main => _main;

    [RelayCommand]
    private void OpenSetAside() => Shell.OpenFolder(Directory.CreateDirectory(Path.Combine(_services.Paths.DataDir, "set-aside")).FullName);

    [RelayCommand]
    private void OpenLogs()
    {
        if (!Shell.OpenFolder(_services.Paths.LogsDir))
            _main.Notify($"Couldn't open the folder automatically. Your logs are in {LogsPath}", isError: true);
    }

    [RelayCommand]
    private void OpenData() => Shell.OpenFolder(_services.Paths.DataDir);

    [RelayCommand]
    private static void OpenPreloader() => Shell.OpenUrl("https://github.com/cueki/casual-pre-loader");
}
