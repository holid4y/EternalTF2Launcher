using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.App.Services;
using Eternal.Core.Persistence;
using Eternal.Core.Platform;
using Eternal.Core.Profiles;
using Eternal.Core.Settings;

namespace Eternal.App.ViewModels;

public sealed partial class ConfigViewModel : PageViewModel
{
    private readonly AppServices _services;
    private readonly MainViewModel _main;
    private readonly List<SettingRowViewModel> _rows = [];

    public ConfigViewModel(AppServices services, MainViewModel main)
    {
        _services = services;
        _main = main;
        _showAdvanced = services.Launcher.Settings.ShowAdvancedSettings;

        foreach (var category in SettingsCatalog.Categories)
        {
            var vm = new SettingCategoryViewModel(category.Id, category.Title, category.Summary);
            foreach (var definition in category.Settings)
            {
                SettingRowViewModel row = definition switch
                {
                    ToggleSetting t => new ToggleRowViewModel(t, services.Game.Settings),
                    SliderSetting s => new SliderRowViewModel(s, services.Game.Settings),
                    ChoiceSetting c => new ChoiceRowViewModel(c, services.Game.Settings),
                    TextSetting x => new TextRowViewModel(x, services.Game.Settings),
                    _ => throw new InvalidOperationException(definition.Id),
                };
                if (!row.Applies || !services.GameInfo.Supports(definition))
                    continue;
                vm.Rows.Add(row);
                _rows.Add(row);
            }
            Categories.Add(vm);
        }
        Crosshair = new CrosshairPreviewViewModel(services);
        Sounds = new HitKillSoundsViewModel(services, main, (message, isError) => main.Notify(message, isError));
        if (services.GameInfo.Has(Eternal.Core.Games.GameFeatures.HitKillSounds))
        {
            Sounds.Changed += ShowOwnSounds;
            ShowOwnSounds();
            Categories.Add(new SettingCategoryViewModel("sounds", "Hit & Kill Sounds", "Your own audio files as hit and kill sounds."));
        }
        Categories.Add(new SettingCategoryViewModel("binds", "Binds", "Keys that run commands. Written after your settings, so they win."));
        Categories.Add(new SettingCategoryViewModel("launch", "Launch Options", $"Your own launch options and the full line {services.GameInfo.ShortName} starts with."));
        SelectedCategory = Categories[0];

        services.Game.Settings.Changed += _ => Dispatcher.UIThread.Post(OnSettingsChanged);
        services.Game.Saved += report => Dispatcher.UIThread.Post(() => ShowSave(report));
        services.Preload.StatusChanged += _ => Dispatcher.UIThread.Post(() => OnPropertyChanged(nameof(LaunchLine)));
        LoadBinds();
        RefreshProfiles();
        ApplyVisibility();
    }

    public ObservableCollection<SettingCategoryViewModel> Categories { get; } = [];
    public ObservableCollection<BindRowViewModel> Binds { get; } = [];
    public ObservableCollection<Profile> Profiles { get; } = [];
    public HitKillSoundsViewModel Sounds { get; }
    public CrosshairPreviewViewModel Crosshair { get; }

    private void ShowOwnSounds()
    {
        foreach (var (id, kind) in new[] { ("HitSoundEffect", Eternal.Core.Sounds.SoundKind.Hit), ("KillSoundEffect", Eternal.Core.Sounds.SoundKind.Kill) })
        {
            if (_rows.OfType<ChoiceRowViewModel>().FirstOrDefault(r => r.Definition.Id == id) is { } row)
                row.ShowOwnDefault(Sounds.OwnSoundLabel(kind));
        }
    }

    public override void Close() => Sounds.Close();

    [ObservableProperty] private SettingCategoryViewModel? _selectedCategory;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private IReadOnlyList<SettingRowViewModel> _searchResults = [];
    [ObservableProperty] private bool _showAdvanced;
    [ObservableProperty] private bool _onlyChanged;
    [ObservableProperty] private Profile? _selectedProfile;
    [ObservableProperty] private string _profileMatch = "";
    [ObservableProperty] private string _saveStatus = "";
    [ObservableProperty] private bool _saveProblem;
    [ObservableProperty] private bool _showPreview;

    public bool IsSearching => Search.Trim().Length > 0;
    public bool ShowsSettings => !IsSearching && SelectedCategory is { Id: not ("binds" or "launch" or "sounds") };
    public bool ShowsCrosshair => ShowsSettings && SelectedCategory?.Id == "crosshair";
    public bool ShowsSounds => !IsSearching && SelectedCategory?.Id == "sounds";
    public bool ShowsBinds => !IsSearching && SelectedCategory?.Id == "binds";
    public bool ShowsLaunch => !IsSearching && SelectedCategory?.Id == "launch";
    public bool CanEditProfile => SelectedProfile is { BuiltIn: false };

    public string ExtraArgs
    {
        get => _services.Game.Settings.ExtraLaunchArgs;
        set
        {
            _services.Game.Settings.ExtraLaunchArgs = value ?? "";
            OnPropertyChanged(nameof(ExtraArgsProblem));
            OnPropertyChanged(nameof(LaunchLine));
        }
    }

    public string? ExtraArgsProblem
    {
        get
        {
            if (LaunchOptions.HasUnbalancedQuotes(ExtraArgs))
                return "A quote is never closed, so everything after it would become one argument.";
            var managed = LaunchOptions.ManagedFlagsIn(ExtraArgs);
            return managed.Count == 0
                ? null
                : $"{string.Join(", ", managed)} {(managed.Count == 1 ? "is" : "are")} set by the launcher, so {(managed.Count == 1 ? "it is" : "they are")} ignored here. Use the settings instead.";
        }
    }

    public string LaunchLine
    {
        get
        {
            var tokens = LaunchOptions.Build(_services.Game.Settings, _services.Preload.Record.Installed);
            return tokens.Count == 0 ? $"(no options, {Short} starts with its own settings)" : LaunchOptions.Join(tokens);
        }
    }

    public string AutoexecPreview => string.Join(Environment.NewLine, ManagedBlock.Build(_services.Game.Settings));

    public string AutoexecPath => _services.TfPath is { } tf ? AutoexecFile.Locate(tf) : $"{Short} folder not set";

    private string Short => _services.GameInfo.ShortName;
    public string LaunchTitle => $"{Short} starts with";
    public string LaunchNote => (_services.GameInfo == Eternal.Core.Games.GameCatalog.Tf2
            ? "+exec w/config.cfg is added while mods are applied; it runs the preloader's setup when TF2 boots. "
            : "")
        + $"If you start {Short} from Steam instead of here, copy this line into {Short}'s launch options in Steam.";

    partial void OnSearchChanged(string value)
    {
        var query = value.Trim();
        SearchResults = query.Length == 0 ? [] : _rows.Where(r => r.Matches(query)).ToArray();
        OnPropertyChanged(nameof(IsSearching));
        OnPropertyChanged(nameof(ShowsSettings));
        OnPropertyChanged(nameof(ShowsSounds));
        OnPropertyChanged(nameof(ShowsBinds));
        OnPropertyChanged(nameof(ShowsLaunch));
        OnPropertyChanged(nameof(ShowsCrosshair));
    }

    public void ShowSounds() => SelectedCategory = Categories.First(c => c.Id == "sounds");

    partial void OnSelectedCategoryChanged(SettingCategoryViewModel? value)
    {
        OnPropertyChanged(nameof(ShowsSettings));
        OnPropertyChanged(nameof(ShowsSounds));
        OnPropertyChanged(nameof(ShowsBinds));
        OnPropertyChanged(nameof(ShowsLaunch));
        OnPropertyChanged(nameof(ShowsCrosshair));
        if (value?.Id == "launch")
            OnPropertyChanged(nameof(LaunchLine));
        if (value?.Id == "crosshair")
        {
            Crosshair.FindHud();
            Crosshair.Refresh();
        }
    }

    partial void OnShowAdvancedChanged(bool value)
    {
        _services.Launcher.Update(s => s.ShowAdvancedSettings = value);
        ApplyVisibility();
    }

    partial void OnOnlyChangedChanged(bool value) => ApplyVisibility();

    partial void OnSelectedProfileChanged(Profile? value) => OnPropertyChanged(nameof(CanEditProfile));

    partial void OnShowPreviewChanged(bool value) => OnPropertyChanged(nameof(AutoexecPreview));

    private void ApplyVisibility()
    {
        foreach (var category in Categories)
        {
            category.VisibleRows = category.Rows.Where(r => OnlyChanged ? r.IsTouched : ShowAdvanced || !r.IsAdvanced || r.IsTouched).ToArray();
            category.ChangedCount = category.Rows.Count(r => r.IsTouched);
            category.AdvancedHidden = OnlyChanged ? 0 : category.Rows.Count(r => r.IsAdvanced && !r.IsTouched && !ShowAdvanced);
        }
    }

    private void OnSettingsChanged()
    {
        foreach (var row in _rows)
            row.Refresh();
        foreach (var category in Categories)
            category.ChangedCount = category.Rows.Count(r => r.IsTouched);
        OnPropertyChanged(nameof(LaunchLine));
        if (ShowPreview)
            OnPropertyChanged(nameof(AutoexecPreview));
        if (ShowsCrosshair)
            Crosshair.Refresh();
        if (OnlyChanged)
            ApplyVisibility();
        UpdateProfileMatch();
        if (!RowsShowSavedBinds())
            LoadBinds();
    }

    private void ShowSave(SaveReport report)
    {
        SaveProblem = !report.ConfigSaved || report.Autoexec.Status == AutoexecStatus.Failed;
        SaveStatus = (report.ConfigSaved, report.Autoexec.Status) switch
        {
            (false, _) => $"Settings not saved: {report.ConfigError}",
            (true, AutoexecStatus.Failed) => $"Saved, but autoexec.cfg wasn't updated: {report.Autoexec.Error}",
            (true, AutoexecStatus.NoGameFolder) => $"Saved. Set your {Short} folder in the Launcher tab to apply it to the game.",
            (true, AutoexecStatus.LeftAlone) => "Saved here only. Turn on writing to autoexec.cfg in the Launcher tab to apply it to the game.",
            _ => $"Saved and written to {Path.GetFileName(Path.GetDirectoryName(report.Autoexec.Path ?? "") ?? "")}/autoexec.cfg",
        };
        if (report.Viewmodels is { Status: ViewmodelStatus.Failed or ViewmodelStatus.NoLayout } vm)
        {
            SaveProblem = true;
            SaveStatus += $". See-through weapons couldn't be set up: {vm.Error}";
        }
        else if (report.Viewmodels is { Status: ViewmodelStatus.Applied, From: { } from })
        {
            SaveStatus += $". See-through weapons ride on {from}.";
        }
    }

    [RelayCommand]
    private async Task RetrySaveAsync() => ShowSave(await _services.Game.ReapplyAsync());

    [RelayCommand]
    private async Task ResetAllAsync()
    {
        if (!await _main.ConfirmAsync("Reset everything", $"Put every setting back to {Short}'s default? Binds and your own launch options are kept.", "Reset", danger: true))
            return;
        _services.Game.Settings.Apply(new Dictionary<string, System.Text.Json.Nodes.JsonNode?>(), complete: true);
    }

    [RelayCommand]
    private async Task ImportAutoexecAsync()
    {
        if (_services.TfPath is null || AtomicFile.ReadAllTextOrNull(AutoexecFile.Locate(_services.TfPath)) is not { } text)
        {
            await _main.AlertAsync("Nothing to read", $"No autoexec.cfg was found in your {Short} folder.");
            return;
        }
        var values = ObservedSettings.ImportFromAutoexec(text);
        _services.Game.Settings.Apply(values.ToDictionary(kv => kv.Key, kv => (System.Text.Json.Nodes.JsonNode?)kv.Value));
        _main.Notify($"Read {values.Count} settings from autoexec.cfg.");
    }

    [RelayCommand]
    private async Task CopyLaunchLineAsync() => await Pickers.CopyAsync(LaunchLine);

    [RelayCommand]
    private void OpenCfgFolder()
    {
        if (_services.TfPath is { } tf)
            Shell.OpenFolder(Path.GetDirectoryName(AutoexecFile.Locate(tf)));
    }

    private string? ReadUserAutoexec() =>
        _services.TfPath is { } tf && AtomicFile.ReadAllBytesOrNull(AutoexecFile.Locate(tf)) is { } bytes
            ? AutoexecDocument.Parse(AutoexecFile.Decode(bytes)).UserContent
            : null;
}
