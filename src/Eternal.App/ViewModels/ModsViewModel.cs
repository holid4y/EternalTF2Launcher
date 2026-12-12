using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.App.Services;
using Eternal.Core.Engine;
using Eternal.Core.Logging;
using Eternal.Core.Mods;
using Eternal.Core.Platform;

namespace Eternal.App.ViewModels;

public enum ModsPage { Library, Modpacks, GameBanana }

public sealed record SharedModPlan(string Name, ModKind Kind, string? Source, Eternal.Core.Profiles.BundledMod? Bundled);

public sealed record ImportResult(IReadOnlyList<string> Imported, IReadOnlyList<string> Problems, bool WasCanceled)
{
    public static ImportResult Canceled { get; } = new([], [], true);

    public static ImportResult Failed(string problem) => new([], [problem], false);
}

public sealed partial class ModsViewModel : PageViewModel
{
    private readonly AppServices _services;
    private readonly IDialogs _dialogs;
    private readonly MainViewModel _main;

    public ModsViewModel(AppServices services, MainViewModel main)
    {
        _services = services;
        _dialogs = main;
        _main = main;
        Selection = new ModSelectionViewModel(this, services.Mods, main);
        Packs = new ModpacksViewModel(services, this, main);
        Updates = new ModUpdatesViewModel(services, this, main);
        services.Mods.Changed += () => Dispatcher.UIThread.Post(SyncRows);
        services.Preload.StatusChanged += _ => Dispatcher.UIThread.Post(RefreshStatus);
        services.Runtime.StatusChanged += _ => Dispatcher.UIThread.Post(RefreshEngine);
        RefreshEngine();
        RefreshStatus();
        LoadOptions();
        View = new ViewOptions(services.Launcher, s => s.Library, textHeight: 62);
        GameBanana = new GameBananaViewModel(services, this);
    }

    public ModUpdatesViewModel Updates { get; }

    protected override void OnFirstActivation() => Updates.CheckIfDue();
    protected override void OnReturn() => Updates.CheckIfDue();

    internal void ShowUpdates()
    {
        foreach (var row in Rows)
            row.HasUpdate = Updates.For(row) is not null;
    }

    public ModSelectionViewModel Selection { get; }

    public GameBananaViewModel GameBanana { get; }

    // The preloader applies these options in TF2's build only.
    public bool HasBuildOptions => _services.GameInfo == Eternal.Core.Games.GameCatalog.Tf2;
    public string CustomFolderLabel => $"{_services.GameInfo.ModDir}/custom";

    public override void Close()
    {
        GameBanana.Close();
        Packs.Close();
        Updates.Close();
    }

    public ViewOptions View { get; }
    public ModpacksViewModel Packs { get; }

    [ObservableProperty] private ModsPage _shown;

    public bool ShowingLibrary => Shown == ModsPage.Library;
    public bool ShowingPacks => Shown == ModsPage.Modpacks;

    public bool Browsing
    {
        get => Shown == ModsPage.GameBanana;
        set => Shown = value ? ModsPage.GameBanana : ModsPage.Library;
    }

    partial void OnShownChanged(ModsPage value)
    {
        OnPropertyChanged(nameof(ShowingLibrary));
        OnPropertyChanged(nameof(ShowingPacks));
        OnPropertyChanged(nameof(Browsing));
        if (value == ModsPage.GameBanana)
            GameBanana.Activate();
        else if (value == ModsPage.Modpacks)
            Packs.Activate();
    }

    [RelayCommand]
    private void ShowLibrary() => Shown = ModsPage.Library;

    [RelayCommand]
    private void ShowModpacks() => Shown = ModsPage.Modpacks;

    [RelayCommand]
    private void ShowGameBanana() => Shown = ModsPage.GameBanana;

    public void Browse(Eternal.Core.GameBanana.Submission submission)
    {
        Browsing = true;
        GameBanana.Show(submission);
    }

    internal void Notify(string message, bool isError = false) => _main.Notify(message, isError);

    public ObservableCollection<ModRowViewModel> Rows { get; } = [];
    public ObservableCollection<ModRowViewModel> Visible { get; } = [];
    public string[] Filters { get; } = ["All mods", "Enabled", "Disabled", "Particles"];

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private string _filter = "All mods";
    [ObservableProperty] private ModRowViewModel? _selected;
    [ObservableProperty] private bool _engineReady;
    [ObservableProperty] private bool _engineNeedsSetup;
    [ObservableProperty] private bool _engineChecking;
    [ObservableProperty] private bool _engineBroken;
    [ObservableProperty] private string _engineMessage = "";
    [ObservableProperty] private string _setupLog = "";
    [ObservableProperty] private bool _settingUp;
    [ObservableProperty] private bool _wineMissing;
    [ObservableProperty] private bool _importing;
    [ObservableProperty] private string _importMessage = "";
    [ObservableProperty] private double _importProgress;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _statusProblem;
    [ObservableProperty] private bool _building;
    [ObservableProperty] private double _buildProgress;
    [ObservableProperty] private IReadOnlyList<string> _warnings = [];
    [ObservableProperty] private bool _disablePaintColors;
    [ObservableProperty] private bool _showConsole = true;
    [ObservableProperty] private bool _fixModelPaths = true;
    [ObservableProperty] private bool _skipQuickPrecache;
    [ObservableProperty] private string _upstreamVersion = "";

    public bool HasWarnings => Warnings.Count > 0;
    public bool IsEmpty => EngineReady && Rows.Count == 0;
    public bool NoMatches => Rows.Count > 0 && Visible.Count == 0;
    public bool HasSelection => Selected is not null;

    partial void OnSearchChanged(string value) => ApplyFilter();
    partial void OnFilterChanged(string value) => ApplyFilter();
    partial void OnSelectedChanged(ModRowViewModel? oldValue, ModRowViewModel? newValue)
    {
        if (oldValue is not null)
            oldValue.IsSelected = false;
        if (newValue is not null)
            newValue.IsSelected = true;
        OnPropertyChanged(nameof(HasSelection));
    }
    partial void OnWarningsChanged(IReadOnlyList<string> value) => OnPropertyChanged(nameof(HasWarnings));

    partial void OnDisablePaintColorsChanged(bool value) => SaveOptions();
    partial void OnShowConsoleChanged(bool value) => SaveOptions();
    partial void OnFixModelPathsChanged(bool value) => SaveOptions();
    partial void OnSkipQuickPrecacheChanged(bool value) => SaveOptions();

    private bool _loadingOptions;

    private void LoadOptions()
    {
        _loadingOptions = true;
        var o = _services.Mods.State.Options;
        DisablePaintColors = o.DisablePaintColors;
        ShowConsole = o.ShowConsole;
        FixModelPaths = o.FixModelPaths;
        SkipQuickPrecache = o.SkipQuickPrecache;
        _loadingOptions = false;
    }

    private void SaveOptions()
    {
        if (_loadingOptions)
            return;
        _services.Mods.SetOptions(new ModBuildOptions
        {
            DisablePaintColors = DisablePaintColors,
            ShowConsole = ShowConsole,
            FixModelPaths = FixModelPaths,
            SkipQuickPrecache = SkipQuickPrecache,
        });
    }

    public string DisplayNameOf(string name) => Rows.FirstOrDefault(r => r.Name == name)?.DisplayName ?? name;

    public void EngineStarted() => Dispatcher.UIThread.Post(() => { RefreshEngine(); SyncRows(); });

    private void RefreshEngine()
    {
        var status = _services.Runtime.Status;
        EngineReady = status.IsReady;
        EngineChecking = status.State is EngineState.Checking or EngineState.SettingUp;
        EngineNeedsSetup = status.State is EngineState.NeedsSetup;
        EngineBroken = status.State is EngineState.NoPython or EngineState.Broken or EngineState.Missing;
        EngineMessage = status.Message;
        WineMissing = HasBuildOptions && status.WineAvailable == false;
        UpstreamVersion = status.UpstreamVersion is null ? "" : $"casual-pre-loader {status.UpstreamVersion}";
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void RefreshStatus()
    {
        var status = _services.Preload.Status;
        Building = status.Phase == PreloadPhase.Building;
        BuildProgress = status.Percent;
        StatusProblem = status.Phase is PreloadPhase.Failed or PreloadPhase.Blocked;
        Warnings = status.Warnings;
        StatusText = status.Phase switch
        {
            PreloadPhase.Building => status.Message,
            PreloadPhase.Pending => "Waiting to apply your changes…",
            PreloadPhase.Failed or PreloadPhase.Blocked => status.Message,
            _ when status.Installed && status.AppliedAt is { } at => $"Applied to the game {MainViewModel.Ago(at)}",
            _ => "The game files are vanilla.",
        };
    }

    private void SyncRows()
    {
        var items = _services.Mods.Items;
        var byName = Rows.ToDictionary(r => (r.Name, r.Item.Kind));
        var next = new List<ModRowViewModel>();
        foreach (var item in items)
        {
            if (byName.TryGetValue((item.Name, item.Kind), out var row))
                row.Update(item);
            else
                row = new ModRowViewModel(item, this);
            next.Add(row);
        }

        var selected = Selected;
        Rows.Clear();
        foreach (var row in next)
            Rows.Add(row);
        ApplyFilter();
        Selected = selected is not null ? Rows.FirstOrDefault(r => r.Name == selected.Name && r.Item.Kind == selected.Item.Kind) : null;

        var enabled = items.Count(i => i.Enabled);
        Summary = items.Count == 0 ? "No mods yet" : $"{enabled} of {items.Count} enabled";
        Selection.Refresh();
        Packs.RefreshMine();
        ShowUpdates();
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void ApplyFilter()
    {
        var query = Search.Trim();
        var keep = Rows.Where(r =>
            (Filter switch
            {
                "Enabled" => r.Enabled,
                "Disabled" => !r.Enabled,
                "Particles" => r.Item.Kind == ModKind.Particle,
                _ => true,
            })
            && (query.Length == 0 || r.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase) || r.Badge?.Contains(query, StringComparison.OrdinalIgnoreCase) == true));
        Visible.Clear();
        foreach (var row in keep)
            Visible.Add(row);
        OnPropertyChanged(nameof(NoMatches));
    }

    internal void SetEnabled(ModRowViewModel row, bool enabled) => _services.Mods.SetEnabled(row.Name, row.Item.Kind, enabled);

    [RelayCommand]
    private async Task SetupEngineAsync()
    {
        SettingUp = true;
        SetupLog = "";
        var log = new Progress<string>(line => SetupLog = (SetupLog + line + "\n")[^Math.Min(SetupLog.Length + line.Length + 1, 4000)..]);
        try
        {
            if (await _services.Runtime.SetupAsync(log))
                await _services.StartAsync();
        }
        finally
        {
            SettingUp = false;
            RefreshEngine();
        }
    }

    [RelayCommand]
    private async Task RecheckEngineAsync()
    {
        await _services.StartAsync();
        RefreshEngine();
    }

    [RelayCommand]
    private static void GetPython() => Shell.OpenUrl("https://www.python.org/downloads/");

    [RelayCommand]
    private void MoveUp(ModRowViewModel? row)
    {
        if ((row ?? Selected) is { } r)
            MoveTo(r, Math.Max(0, IndexOf(r) - 1));
    }

    [RelayCommand]
    private void MoveDown(ModRowViewModel? row)
    {
        if ((row ?? Selected) is { } r)
            MoveTo(r, IndexOf(r) + 1);
    }

    [RelayCommand]
    private void MoveTop(ModRowViewModel? row)
    {
        if ((row ?? Selected) is { } r)
            MoveTo(r, 0);
    }

    [RelayCommand]
    private void MoveBottom(ModRowViewModel? row)
    {
        if ((row ?? Selected) is { } r)
            MoveTo(r, int.MaxValue);
    }

    [RelayCommand]
    private async Task RemoveAsync(ModRowViewModel? row)
    {
        if ((row ?? Selected) is not { } r || r.Item.Managed)
            return;
        if (!await _dialogs.ConfirmAsync("Remove mod", $"Delete {r.DisplayName} from your library? The original file you imported is not touched.", "Remove", danger: true))
            return;
        Log.Info($"Removing mod {r.Item.Name}");
        var result = await _services.Mods.RemoveAsync([r.Item]);
        if (!result.Success)
            await _dialogs.AlertAsync("Couldn't remove", result.ErrorSummary);
    }

    [RelayCommand]
    private async Task ChangeThumbnailAsync(ModRowViewModel? row)
    {
        if ((row ?? Selected) is not { } r)
            return;
        var files = await Pickers.OpenFilesAsync($"Picture for {r.DisplayName}", false, "Images", "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp");
        if (files.Count == 0)
            return;
        var png = await Task.Run(() => ThumbnailMaker.FromFile(files[0]));
        if (png is null)
        {
            await _dialogs.AlertAsync("Unsupported picture", "That file couldn't be read as an image.");
            return;
        }
        _services.Mods.Thumbnails.Save(r.Name, png);
        _services.Mods.ThumbnailChanged();
    }

    [RelayCommand]
    private void RemoveThumbnail(ModRowViewModel? row)
    {
        if ((row ?? Selected) is not { } r)
            return;
        _services.Mods.Thumbnails.Delete(r.Name);
        _services.Mods.ThumbnailChanged();
    }

    [RelayCommand]
    private void EnableAll() => _services.Mods.SetAllEnabled(true);

    [RelayCommand]
    private async Task RestoreVanillaAsync()
    {
        if (!await _dialogs.ConfirmAsync("Restore vanilla",
                "Turn every mod off, your hit and kill sounds included, and remove the preload from the game folder? Your library stays as it is, so you can switch mods back on later.",
                "Restore vanilla"))
            return;
        Log.Info("Restoring vanilla");
        _main.Config.Sounds.Enabled = false;
        _services.Mods.SetAllEnabled(false, includeManaged: true);
        _services.Preload.BuildNow();
    }

    [RelayCommand]
    private void OpenSounds()
    {
        _main.Navigate("config");
        _main.Config.ShowSounds();
    }

    [RelayCommand]
    private void SyncNow() => _services.Preload.BuildNow();

    [RelayCommand]
    private void OpenLibrary() => Shell.OpenFolder(Path.Combine(_services.Paths.EngineDataDir, "mods"));

    [RelayCommand]
    private void OpenCustomFolder()
    {
        if (_services.TfPath is { } tf)
            Shell.OpenFolder(Path.Combine(tf, "custom"));
    }

    [RelayCommand]
    private void OpenEngineLog() => Shell.OpenFolder(_services.Paths.LogsDir);
}
