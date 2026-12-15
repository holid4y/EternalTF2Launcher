using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.App.Services;
using Eternal.App.Theming;
using Eternal.Core.Engine;
using Eternal.Core.Games;
using Eternal.Core.Logging;
using Eternal.Core.Mods;
using Eternal.Core.Platform;
using Eternal.Core.Settings;
using Eternal.Core.Steam;
using Eternal.Core.Updates;

namespace Eternal.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDialogs
{
    private readonly AppServices _services;
    private readonly DispatcherTimer _gameWatch;
    private CancellationTokenSource? _launch;
    private DateTimeOffset? _launchedAt;

    public MainViewModel(AppServices services, ThemeService theme, UpdateViewModel? updates = null)
    {
        _services = services;
        Theme = theme;
        SteamFiles = new SteamFilesViewModel(services, this);
        Sync = new SyncViewModel(services, this);
        Home = new HomeViewModel(services, this);
        Servers = new ServersViewModel(services, this);
        Mods = new ModsViewModel(services, this);
        Backpack = new BackpackViewModel(services, this);
        Screenshots = new ScreenshotsViewModel(services, this);
        Config = new ConfigViewModel(services, this);
        Updates = updates ?? new UpdateViewModel(services, this, UpdateClient.Shared,
            typeof(MainViewModel).Assembly.GetName().Version ?? new Version(2, 0, 0));
        Updates.Attach(this, services.Launcher);
        Launcher = new LauncherViewModel(services, this, theme);

        BuildTabs();
        services.Launcher.Changed += () => Dispatcher.UIThread.Post(BuildTabs);
        services.Preload.StatusChanged += _ => Dispatcher.UIThread.Post(RefreshDock);
        services.Runtime.StatusChanged += _ => Dispatcher.UIThread.Post(RefreshDock);
        services.Game.Settings.Changed += _ => Dispatcher.UIThread.Post(RefreshDock);
        services.Notice += message => Dispatcher.UIThread.Post(() => Notify(message));
        foreach (var notice in services.Notices)
            Notify(notice);

        _gameWatch = new DispatcherTimer(TimeSpan.FromSeconds(3), DispatcherPriority.Background, (_, _) => WatchGame());
        _gameWatch.Start();
        RefreshDock();
        _ = ShowGameLogoAsync();
    }

    public ThemeService Theme { get; }
    public SteamFilesViewModel SteamFiles { get; }
    public SyncViewModel Sync { get; }
    public HomeViewModel Home { get; }
    public ServersViewModel Servers { get; }
    public ModsViewModel Mods { get; }
    public BackpackViewModel Backpack { get; }
    public ScreenshotsViewModel Screenshots { get; }
    public ConfigViewModel Config { get; }
    public LauncherViewModel Launcher { get; }
    public string Version { get; } = typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "2.0.0";

    public ObservableCollection<TabViewModel> Tabs { get; } = [];
    public ObservableCollection<GameChoiceViewModel> Games { get; } = [];
    public string GameName => _services.GameInfo.Name;
    public bool ShowsModStatus => _services.GameInfo.Has(GameFeatures.Mods);
    private string Short => _services.GameInfo.ShortName;
    public ObservableCollection<NoticeViewModel> Notices { get; } = [];
    private const string DiscordInvite = "https://discord.gg/D6sHkCYk5q";
    private const string Website = "https://www.redeeternal.com.br/launcher/";
    private const string GitHubPage = "https://github.com/holid4y/EternalTF2Launcher";

    public UpdateViewModel Updates { get; }

    [ObservableProperty] private TabViewModel? _selectedTab;
    [ObservableProperty] private DialogViewModel? _dialog;
    [ObservableProperty] private ImportChoiceViewModel? _importChoice;
    [ObservableProperty] private GameFolderReviewViewModel? _folderReview;
    [ObservableProperty] private PlayState _playState;
    [ObservableProperty] private string _playLabel = "PLAY";
    [ObservableProperty] private string _dockTitle = "";
    [ObservableProperty] private string _dockDetail = "";
    [ObservableProperty] private bool _dockBusy;
    [ObservableProperty] private bool _dockProblem;
    [ObservableProperty] private double _dockProgress;
    [ObservableProperty] private bool _dockIndeterminate;
    [ObservableProperty] private string _launchSummary = "";
    [ObservableProperty] private string? _playHint;
    [ObservableProperty] private bool _gamesOpen;
    [ObservableProperty] private Avalonia.Media.Imaging.Bitmap? _gameLogo;

    public event Action<GameDefinition>? GameSwitchRequested;

    [RelayCommand]
    private void ToggleGames()
    {
        if (!GamesOpen)
            RefreshGames();
        GamesOpen = !GamesOpen;
    }

    // Looked up each time the menu opens, so a game installed meanwhile shows as installed.
    private void RefreshGames()
    {
        Games.Clear();
        foreach (var game in GameCatalog.All)
        {
            var current = game == _services.GameInfo;
            var remembered = _services.Launcher.Settings.KnownPath(game.Id);
            var folder = current ? _services.TfPath : SteamLocator.IsTf2Folder(remembered) ? remembered : SteamLocator.FindGame(game);
            var choice = new GameChoiceViewModel(game, current || folder is not null, current);
            Games.Add(choice);
            _ = ShowLogoAsync(choice, folder);
        }
    }

    private async Task ShowLogoAsync(GameChoiceViewModel choice, string? folder) =>
        choice.Logo = await GameLogos.GetAsync(choice.Game, folder, _services.Images);

    private async Task ShowGameLogoAsync() =>
        GameLogo = await GameLogos.GetAsync(_services.GameInfo, _services.TfPath, _services.Images);

    [RelayCommand]
    private void ChooseGame(GameChoiceViewModel? choice)
    {
        GamesOpen = false;
        if (choice is null || choice.IsCurrent)
            return;
        if (!choice.Installed)
            Shell.OpenSteam(choice.Game.StorePage);
        else if (WhyGameCannotChange() is { } reason)
            Notify(reason);
        else
            GameSwitchRequested?.Invoke(choice.Game);
    }

    // One game at a time: nothing that writes into a game folder is left running behind a switch.
    private string? WhyGameCannotChange()
    {
        if (_launch is not null)
            return $"{GameName} is starting. Switch games once it has.";
        if (_services.Preload.Status.Phase == PreloadPhase.Building)
            return "Mods are being applied. Switch games once that's done.";
        if (Sync.Busy)
            return "A server's files are being installed. Switch games once that's done.";
        return Mods.Importing ? "A mod is being imported. Switch games once that's done." : null;
    }

    // Stops what this game's pages keep running, before the launcher moves to another game.
    public void Close()
    {
        _gameWatch.Stop();
        SteamFiles.Close();
        Sync.Close();
        foreach (var page in new PageViewModel[] { Home, Servers, Mods, Backpack, Screenshots, Config, Launcher })
            page.Close();
    }

    private bool Offers(string tab) => tab switch
    {
        "servers" => _services.GameInfo.Has(GameFeatures.Servers),
        "mods" => _services.GameInfo.Has(GameFeatures.Mods),
        "backpack" => _services.GameInfo.Has(GameFeatures.Backpack),
        "screenshots" => _services.GameInfo.Has(GameFeatures.Screenshots),
        "config" => _services.GameInfo.Has(GameFeatures.Settings),
        _ => true,
    };

    public bool CanPlay => PlayState is PlayState.Ready or PlayState.Preparing && _launch is null;

    partial void OnSelectedTabChanged(TabViewModel? oldValue, TabViewModel? newValue)
    {
        if (oldValue is not null)
            _services.Previews.Stop();
        newValue?.Page.Activate();
    }

    partial void OnPlayStateChanged(PlayState value) => OnPropertyChanged(nameof(CanPlay));

    private void BuildTabs()
    {
        var pages = new Dictionary<string, PageViewModel>
        {
            ["home"] = Home,
            ["servers"] = Servers,
            ["mods"] = Mods,
            ["backpack"] = Backpack,
            ["screenshots"] = Screenshots,
            ["config"] = Config,
            ["launcher"] = Launcher,
        };
        var wanted = _services.Launcher.Settings.NormalizedTabs().Where(t => t.Visible && Offers(t.Id)).Select(t => t.Id).ToList();
        if (Tabs.Select(t => t.Id).SequenceEqual(wanted))
            return;

        var selected = SelectedTab?.Id ?? _services.Launcher.Settings.StartTab;
        Tabs.Clear();
        foreach (var id in wanted)
            Tabs.Add(new TabViewModel(id, TitleOf(id).ToUpperInvariant(), pages[id]));
        SelectedTab = Tabs.FirstOrDefault(t => t.Id == selected) ?? Tabs.First();
    }

    public static string TitleOf(string id) => id switch
    {
        "home" => "Home",
        "servers" => "Servers",
        "mods" => "Mods",
        "backpack" => "Backpack",
        "screenshots" => "Screenshots",
        "config" => "Config",
        "launcher" => "Launcher",
        _ => id,
    };

    public void Navigate(string id)
    {
        if (Tabs.FirstOrDefault(t => t.Id == id) is { } tab)
            SelectedTab = tab;
    }

    public async Task StartAsync()
    {
        var review = await AskAboutGameFolderAsync();
        try
        {
            await _services.StartAsync();
        }
        catch (Exception ex)
        {
            Log.Error("Engine start failed", ex);
            Notify($"The mod engine couldn't start: {ex.Message}", isError: true);
        }
        RefreshDock();
        Mods.EngineStarted();
        if (review is not null)
            await ApplyGameFolderChoicesAsync(review);
        await Updates.StartAsync();
    }

    public void Notify(string message, bool isError = false)
    {
        if (Notices.Any(n => n.Message == message))
            return;
        Notices.Add(new NoticeViewModel(message, isError, n => Notices.Remove(n)));
        while (Notices.Count > 3)
            Notices[0].DismissCommand.Execute(null);
    }

    private void RefreshDock()
    {
        var status = _services.Preload.Status;
        var engine = _services.Runtime.Status;
        var settings = _services.Game.Settings;
        var running = _services.GameRunning;

        var managed = _services.GameInfo.Has(GameFeatures.Mods);
        var launchable = _services.GameInfo.Has(GameFeatures.Launch);

        DockBusy = managed && (status.Phase == PreloadPhase.Building || engine.State is EngineState.Checking or EngineState.SettingUp);
        DockProblem = managed && (status.Phase is PreloadPhase.Failed or PreloadPhase.Blocked || engine.State is EngineState.Broken or EngineState.Missing);
        DockIndeterminate = DockBusy && status.Percent <= 0;
        DockProgress = status.Percent;

        (DockTitle, DockDetail) = (status.Phase, engine.State) switch
        {
            _ when !managed => (GameName, "Mods for this game come in a later version"),
            (PreloadPhase.Building, _) => ("Applying mods", status.Message),
            (PreloadPhase.Failed, _) => ("Mods not applied", status.Message),
            (PreloadPhase.Blocked, _) => ("Mods waiting", status.Message),
            (PreloadPhase.Pending, _) => ("Changes pending", "Applying in a moment…"),
            (_, EngineState.Checking) => ("Checking mod engine", ""),
            (_, EngineState.SettingUp) => ("Setting up mod engine", ""),
            (_, EngineState.NeedsSetup or EngineState.NoPython) => ("Mods unavailable", "The mod engine needs setup. Open the Mods tab."),
            (_, EngineState.Broken or EngineState.Missing) => ("Mod engine problem", engine.Message),
            _ when status.Installed => ($"{status.ActiveMods} mod{(status.ActiveMods == 1 ? "" : "s")} ready", status.AppliedAt is { } at ? $"Applied {Ago(at)}" : ""),
            _ => ("Vanilla game", "No mods applied"),
        };

        var mods = Tabs.FirstOrDefault(t => t.Id == "mods");
        if (mods is not null)
            mods.HasAlert = DockProblem;

        if (_launch is null)
        {
            PlayState = running ? PlayState.Running : !launchable || string.IsNullOrWhiteSpace(_services.TfPath) ? PlayState.Unavailable : PlayState.Ready;
            PlayLabel = PlayState switch
            {
                PlayState.Running => "RUNNING",
                PlayState.Unavailable => launchable ? $"SET UP {Short.ToUpperInvariant()}" : "NOT YET",
                _ => "PLAY",
            };
            PlayHint = PlayState switch
            {
                PlayState.Running => $"{GameName} is already running.",
                PlayState.Unavailable when launchable => $"The launcher doesn't know where {GameName} is installed. Set its folder in the Launcher tab.",
                PlayState.Unavailable => $"Starting {GameName} from the launcher comes in a later version.",
                _ => null,
            };
        }

        var mode = settings.Get(SettingsCatalog.Get<ChoiceSetting>("DisplayMode"));
        var parts = new List<string>();
        if (settings.IsTouched(SettingsCatalog.ById["DisplayMode"]))
            parts.Add(mode.Label);
        if (settings.IsTouched(SettingsCatalog.ById["Width"]) || settings.IsTouched(SettingsCatalog.ById["Height"]))
            parts.Add($"{settings.Get(SettingsCatalog.Get<SliderSetting>("Width"))}×{settings.Get(SettingsCatalog.Get<SliderSetting>("Height"))}");
        var dx = settings.Get(SettingsCatalog.Get<ChoiceSetting>("DxLevel"));
        if (dx.Value != "0")
            parts.Add(dx.Label);
        LaunchSummary = parts.Count > 0 ? string.Join(" · ", parts) : $"{Short}'s own video settings";
    }

    [RelayCommand]
    private Task PlayAsync() => LaunchAsync([]);

    public async Task PrepareForExitAsync()
    {
        if (_services.Preload.Status.Phase == PreloadPhase.Building)
        {
            Dialog = new DialogViewModel { Title = "Finishing up", Message = "Waiting for the mod build to finish so the game files stay intact…", ConfirmText = "" };
            await _services.Preload.ShutdownAsync();
        }
    }

    public static string Ago(DateTimeOffset when)
    {
        var span = DateTimeOffset.Now - when;
        return span.TotalMinutes < 1 ? "just now"
            : span.TotalHours < 1 ? $"{(int)span.TotalMinutes} min ago"
            : span.TotalDays < 1 ? $"{(int)span.TotalHours} h ago"
            : when.LocalDateTime.ToString(when.Year == DateTimeOffset.Now.Year ? "d MMM" : "d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
    }
}
