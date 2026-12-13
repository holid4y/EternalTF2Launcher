using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.App.Services;
using Eternal.Core.Engine;
using Eternal.Core.GameBanana;
using Eternal.Core.Logging;
using Eternal.Core.Mods;
using Eternal.Core.Platform;

namespace Eternal.App.ViewModels;

public sealed partial class CollectionItemRow(Submission submission, bool installed) : ObservableObject
{
    public Submission Submission { get; } = submission;
    public bool Installed { get; } = installed;
    public bool IsSound => Submission.Section == Section.Sounds;
    public string Kind => IsSound ? "Sound" : "Mod";

    [ObservableProperty] private bool _picked = !installed;
}

public sealed partial class CollectionViewModel(Collection collection) : ObservableObject
{
    public Collection Collection { get; } = collection;
    public ObservableCollection<CollectionItemRow> Items { get; } = [];

    [ObservableProperty] private string _text = "";
    [ObservableProperty] private bool _loading = true;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string _note = "";

    public int PickedCount => Items.Count(i => i.Picked);
    public bool HasPicked => PickedCount > 0;
    public string InstallLabel => PickedCount == 0 ? "Pick mods to install" : $"Install {Format.Plural(PickedCount, "mod", "mods")}";

    internal void PickedChanged()
    {
        OnPropertyChanged(nameof(PickedCount));
        OnPropertyChanged(nameof(HasPicked));
        OnPropertyChanged(nameof(InstallLabel));
    }
}

public sealed partial class ModpackRow(Modpack pack, int installed) : ObservableObject
{
    public Modpack Pack { get; } = pack;
    public string Name => Pack.Name;
    public string Meta => $"{Format.Plural(Pack.Mods.Count, "mod", "mods")}, {installed} installed";
    public bool AllInstalled => installed == Pack.Mods.Count;
    public bool AnyInstalled => installed > 0;
}

public sealed partial class ModpacksViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly ModsViewModel _mods;
    private readonly MainViewModel _main;
    private readonly GameBananaClient _client;
    private readonly ModpackStore _store;
    private CancellationTokenSource? _query;
    private CancellationTokenSource? _typing;
    private CancellationTokenSource? _install;
    private CancellationTokenSource? _opening;
    private bool _loaded;

    public ModpacksViewModel(AppServices services, ModsViewModel mods, MainViewModel main)
    {
        _services = services;
        _mods = mods;
        _main = main;
        _client = GameBananaClient.For(services.GameInfo);
        _store = new ModpackStore(services.Paths.ModpacksFile);
        _sort = Sorts[1];
        RefreshMine();
    }

    public SortChoice[] Sorts { get; } =
    [
        new(BrowseSort.MostViewed, "Most viewed"),
        new(BrowseSort.MostLiked, "Most liked"),
        new(BrowseSort.RecentlyUpdated, "Recently updated"),
        new(BrowseSort.Newest, "Newest"),
        new(BrowseSort.Name, "Name"),
    ];

    public ObservableCollection<Collection> Collections { get; } = [];
    public ObservableCollection<ModpackRow> Mine { get; } = [];

    [ObservableProperty] private bool _showingMine;
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private SortChoice _sort;
    [ObservableProperty] private int _page = 1;
    [ObservableProperty] private int _pageCount = 1;
    [ObservableProperty] private bool _loading;
    [ObservableProperty] private string? _error;
    [ObservableProperty] private CollectionViewModel? _open;
    [ObservableProperty] private bool _installing;
    [ObservableProperty] private double _installProgress;
    [ObservableProperty] private string _installText = "";

    public bool ShowingCollections => !ShowingMine;
    public bool HasMine => Mine.Count > 0;
    public bool CanGoBack => Page > 1;
    public bool CanGoOn => Page < PageCount;
    public string PageText => $"Page {Page} of {PageCount}";
    public bool NoCollections => !Loading && Error is null && Collections.Count == 0;

    public void Activate()
    {
        if (_loaded)
            return;
        _loaded = true;
        _ = LoadAsync();
    }

    public void Close()
    {
        _query?.Cancel();
        _typing?.Cancel();
        _opening?.Cancel();
        _install?.Cancel();
    }

    partial void OnShowingMineChanged(bool value) => OnPropertyChanged(nameof(ShowingCollections));

    partial void OnSearchChanged(string value)
    {
        _typing?.Cancel();
        _ = SearchSoonAsync((_typing = new CancellationTokenSource()).Token);
    }

    private async Task SearchSoonAsync(CancellationToken typing)
    {
        try
        {
            await Task.Delay(450, typing);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        Page = 1;
        await LoadAsync();
    }

    partial void OnSortChanged(SortChoice value)
    {
        Page = 1;
        _ = LoadAsync();
    }

    [RelayCommand]
    private void ShowCollections() => ShowingMine = false;

    [RelayCommand]
    private void ShowMine() => ShowingMine = true;

    [RelayCommand]
    private async Task NextPageAsync()
    {
        Page++;
        await LoadAsync();
    }

    [RelayCommand]
    private async Task PreviousPageAsync()
    {
        Page = Math.Max(1, Page - 1);
        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        _query?.Cancel();
        var query = _query = new CancellationTokenSource();
        Loading = true;
        Error = null;
        try
        {
            var page = await _client.CollectionsAsync(Search, Sort.Sort, Page, query.Token);
            if (query.IsCancellationRequested)
                return;
            Collections.Clear();
            foreach (var collection in page.Items)
                Collections.Add(collection);
            PageCount = page.PageCount;
            Page = page.Page;
        }
        catch (OperationCanceledException) when (query.IsCancellationRequested)
        {
        }
        catch (GameBananaException ex)
        {
            if (query.IsCancellationRequested)
                return;
            Log.Info($"GameBanana collections failed: {ex.Message}");
            Collections.Clear();
            Error = ex.Message;
        }
        finally
        {
            if (_query == query)
                Loading = false;
            OnPropertyChanged(nameof(CanGoBack));
            OnPropertyChanged(nameof(CanGoOn));
            OnPropertyChanged(nameof(PageText));
            OnPropertyChanged(nameof(NoCollections));
        }
    }

    [RelayCommand]
    private async Task OpenCollectionAsync(Collection? collection)
    {
        if (collection is null)
            return;
        _opening?.Cancel();
        var opening = _opening = new CancellationTokenSource();
        var open = Open = new CollectionViewModel(collection);
        try
        {
            var contents = await _client.CollectionAsync(collection.Id, opening.Token);
            var installed = _mods.InstalledSources();
            var showAdult = _services.Launcher.Settings.GameBanana.ShowAdult;
            open.Text = contents.Text;
            foreach (var item in contents.Items.Visible(showAdult))
            {
                var row = new CollectionItemRow(item, GameBananaViewModel.Installed(installed, item));
                row.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(CollectionItemRow.Picked))
                        open.PickedChanged();
                };
                open.Items.Add(row);
            }
            var hidden = contents.Items.Count - open.Items.Count;
            var unread = contents.Total - contents.Items.Count;
            open.Note = string.Join(" ", new[]
            {
                hidden > 0 ? $"{Format.Plural(hidden, "item is", "items are")} marked 18+ and hidden." : "",
                unread > 0 ? $"Only the first {GameBananaClient.MaxCollectionItems} of {contents.Total} entries are listed." : "",
            }.Where(s => s.Length > 0));
            open.PickedChanged();
        }
        catch (OperationCanceledException) when (opening.IsCancellationRequested)
        {
        }
        catch (GameBananaException ex)
        {
            Log.Info($"GameBanana collection {collection.Id} failed: {ex.Message}");
            open.Error = ex.Message;
        }
        finally
        {
            open.Loading = false;
        }
    }

    [RelayCommand]
    private void Back()
    {
        _opening?.Cancel();
        Open = null;
    }

    [RelayCommand]
    private void OpenOnGameBanana()
    {
        if (Open is { } open)
            Shell.OpenUrl(open.Collection.Url);
    }

    [RelayCommand]
    private async Task InstallCollectionAsync()
    {
        if (Open is not { } open)
            return;
        var picked = open.Items.Where(i => i.Picked).Select(i => i.Submission).ToList();
        await InstallAsync(open.Collection.Name, picked.Select(s => new SharedModPlan(s.Name, ModKind.Addon, s.SourcePrefix, null)).ToList());
        Open = null;
    }

    [RelayCommand]
    private async Task SaveCollectionAsync()
    {
        if (Open is not { } open || open.Items.Count == 0)
            return;
        var pack = new Modpack
        {
            Name = open.Collection.Name.Length > 80 ? open.Collection.Name[..80] : open.Collection.Name,
            Description = $"From {open.Collection.Url}",
            Mods = open.Items.Where(i => i.Picked || i.Installed).Take(Modpack.MaxMods)
                .Select(i => new ModpackMod { Name = i.Submission.Name, Source = i.Submission.SourcePrefix }).ToList(),
        };
        if (pack.Mods.Count > 0)
            await AddAsync(pack);
    }

    [RelayCommand]
    private async Task CreateFromLibraryAsync()
    {
        var pack = Modpack.FromLibrary("", _services.Mods.State.Order.Where(e => e.Enabled));
        if (pack.Mods.Count == 0)
        {
            await _main.AlertAsync("Nothing to pack", "Only mods installed from GameBanana can go in a modpack, and none of your enabled mods came from there.");
            return;
        }
        if (await _main.PromptAsync("New modpack", $"Name the pack of your {Format.Plural(pack.Mods.Count, "enabled GameBanana mod", "enabled GameBanana mods")}.", confirm: "Create") is not { } name
            || name.Trim().Length is 0 or > 80)
            return;
        pack.Name = name.Trim();
        await AddAsync(pack);
    }

    [RelayCommand]
    private async Task ImportCodeAsync()
    {
        if (await _main.PromptAsync("Import a modpack", "Paste the code someone shared. It starts with " + ModpackCodec.Prefix, confirm: "Import") is not { } code
            || string.IsNullOrWhiteSpace(code))
            return;
        await ImportAsync(() => ModpackCodec.Decode(code));
    }

    [RelayCommand]
    private async Task ImportFileAsync()
    {
        var files = await Pickers.OpenFilesAsync("Import a modpack", false, "Modpack", "*.json");
        if (files.Count == 0)
            return;
        await ImportAsync(() => ModpackCodec.FromJson(File.ReadAllText(files[0])));
    }

    private async Task ImportAsync(Func<Modpack> read)
    {
        Modpack pack;
        try
        {
            pack = read();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            await _main.AlertAsync("Couldn't import", ex.Message);
            return;
        }
        await AddAsync(pack);
    }

    private async Task AddAsync(Modpack pack)
    {
        try
        {
            _store.Packs.RemoveAll(p => p.Name == pack.Name);
            _store.Packs.Insert(0, pack);
            _store.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _main.AlertAsync("Couldn't save the modpack", ex.Message);
            return;
        }
        RefreshMine();
        ShowingMine = true;
        _main.Notify($"Saved the modpack {pack.Name}.");
    }

    [RelayCommand]
    private async Task InstallPackAsync(ModpackRow? row)
    {
        if (row is null)
            return;
        var installed = _mods.InstalledSources();
        var missing = row.Pack.Mods.Where(m => !installed.Any(s => s.StartsWith(m.SubmissionPrefix, StringComparison.Ordinal))).ToList();
        await InstallAsync(row.Name, missing.Select(m => new SharedModPlan(m.Name, m.Kind, m.SubmissionPrefix, null)).ToList());
    }

    [RelayCommand]
    private async Task UninstallPackAsync(ModpackRow? row)
    {
        if (row is null)
            return;
        var entries = row.Pack.InstalledFrom(_services.Mods.State.Order);
        var items = _services.Mods.Items.Where(i => entries.Any(e => e.Name == i.Name && e.Kind == i.Kind)).ToList();
        if (items.Count == 0 || !await _main.ConfirmAsync("Uninstall modpack",
                ModSelectionViewModel.RemovalPrompt(items.Select(i => i.Name).ToList()), "Uninstall", danger: true))
            return;
        var result = await _services.Mods.RemoveAsync(items);
        if (!result.Success)
            await _main.AlertAsync("Couldn't uninstall", result.ErrorSummary);
        RefreshMine();
    }

    [RelayCommand]
    private async Task CopyCodeAsync(ModpackRow? row)
    {
        if (row is null)
            return;
        await Pickers.CopyAsync(ModpackCodec.Encode(row.Pack));
        _main.Notify($"Copied the code for {row.Name}.");
    }

    [RelayCommand]
    private async Task ExportAsync(ModpackRow? row)
    {
        if (row is null || await Pickers.SaveFileAsync("Save modpack", $"{row.Name}.json", "json") is not { } path)
            return;
        try
        {
            File.WriteAllText(path, ModpackCodec.ToJson(row.Pack));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _main.AlertAsync("Couldn't save", ex.Message);
        }
    }

    [RelayCommand]
    private async Task DeletePackAsync(ModpackRow? row)
    {
        if (row is null || !await _main.ConfirmAsync("Delete modpack", $"Delete the modpack {row.Name}? Its mods stay in your library.", "Delete", danger: true))
            return;
        _store.Packs.Remove(row.Pack);
        try
        {
            _store.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            await _main.AlertAsync("Couldn't delete", ex.Message);
        }
        RefreshMine();
    }

    [RelayCommand]
    private void CancelInstall() => _install?.Cancel();

    private async Task InstallAsync(string name, IReadOnlyList<SharedModPlan> plan)
    {
        if (plan.Count == 0)
        {
            _main.Notify($"Everything in {name} is already installed.");
            return;
        }
        var install = _install = new CancellationTokenSource();
        Installing = true;
        InstallProgress = 0;
        InstallText = $"Installing {name}: 0 of {plan.Count}";
        IReadOnlyList<string> problems = [];
        try
        {
            problems = await _mods.InstallSharedAsync(plan, new Progress<int>(done =>
            {
                InstallProgress = 100.0 * done / plan.Count;
                InstallText = $"Installing {name}: {done} of {plan.Count}";
            }), install.Token);
        }
        catch (OperationCanceledException)
        {
            _main.Notify($"Stopped installing {name}. What finished stays installed.");
            return;
        }
        finally
        {
            Installing = false;
            RefreshMine();
        }
        if (problems.Count == 0)
            _main.Notify($"Installed {name}. The game files are updated once, now.");
        else
            await _main.AlertAsync($"Some of {name} wasn't installed", string.Join("\n", problems.Take(12)) + (problems.Count > 12 ? $"\nand {problems.Count - 12} more" : ""));
    }

    internal void RefreshMine()
    {
        var installed = _mods.InstalledSources();
        Mine.Clear();
        foreach (var pack in _store.Packs)
            Mine.Add(new ModpackRow(pack, pack.Mods.Count(m => installed.Any(s => s.StartsWith(m.SubmissionPrefix, StringComparison.Ordinal)))));
        OnPropertyChanged(nameof(HasMine));
    }
}
