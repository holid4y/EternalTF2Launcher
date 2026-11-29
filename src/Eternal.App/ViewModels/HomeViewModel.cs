using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.App.Services;
using Eternal.Core.Feed;
using Eternal.Core.GameBanana;
using Eternal.Core.Logging;
using Eternal.Core.Platform;
using Eternal.Core.Steam;

namespace Eternal.App.ViewModels;

public sealed record NewsPostRow(string Date, string Url);

public sealed record NewsRow(NewsItem Item, string Game)
{
    public string Title => Item.Posts.Count > 1 ? $"{Item.Posts.Count} {Game} updates" : Item.Title;
    public string Summary => Item.Summary;
    public string ImageUrl => Item.Picture;
    public bool IsGroup => Item.Posts.Count > 1;
    public string When => $"{Item.Date.LocalDateTime:d MMM yyyy} · {Item.Source}";
    public IReadOnlyList<NewsPostRow> Posts { get; } =
        [.. Item.Posts.Select(p => new NewsPostRow(p.Date.LocalDateTime.ToString("d MMM", CultureInfo.InvariantCulture), p.Url))];
}

public sealed partial class HomeViewModel : PageViewModel
{
    private readonly AppServices _services;
    private readonly MainViewModel _main;
    private IReadOnlyList<Submission> _latestMods = [];
    private bool _showAdult;

    public HomeViewModel(AppServices services, MainViewModel main)
    {
        _services = services;
        _main = main;
        _showAdult = services.Launcher.Settings.GameBanana.ShowAdult;
        Account = SteamLocator.ActiveAccount()?.PersonaName ?? "";
        services.Launcher.Changed += () => Dispatcher.UIThread.Post(() =>
        {
            var showAdult = _services.Launcher.Settings.GameBanana.ShowAdult;
            if (showAdult == _showAdult)
                return;
            _showAdult = showAdult;
            ShowFreshMods();
        });
    }

    public ObservableCollection<NewsRow> News { get; } = [];
    public ObservableCollection<SubmissionCard> FreshMods { get; } = [];
    public MainViewModel Main => _main;

    [ObservableProperty] private bool _loadingNews;
    [ObservableProperty] private string? _newsError;
    [ObservableProperty] private bool _loadingMods;
    [ObservableProperty] private string? _modsError;
    [ObservableProperty] private string _account;

    public string Greeting => string.IsNullOrWhiteSpace(Account) ? "Not signed in to Steam" : $"Welcome back, {Account}";
    public string Tf2Folder => _services.TfPath ?? "Not found";
    public bool Tf2Found => SteamLocator.IsTf2Folder(_services.TfPath);

    private Eternal.Core.Games.GameDefinition Game => _services.GameInfo;
    public bool ShowsMods => Game.Has(Eternal.Core.Games.GameFeatures.GameBanana);
    public bool ShowsNews => Game.Has(Eternal.Core.Games.GameFeatures.News);
    public bool ShowsBackpack => Game.Has(Eternal.Core.Games.GameFeatures.Backpack);
    public bool ShowsManageMods => Game.Has(Eternal.Core.Games.GameFeatures.Mods);
    public bool ShowsConfig => Game.Has(Eternal.Core.Games.GameFeatures.Settings);
    public string NewsHeading => $"{Game.ShortName.ToUpperInvariant()} NEWS";
    public string FolderLabel => $"{Game.ShortName} folder";
    public string FolderProblem => $"Not a {Game.ShortName} folder. Fix it in the Launcher tab.";

    protected override void OnFirstActivation() => _ = RefreshAsync();

    [RelayCommand]
    private async Task RefreshAsync()
    {
        await Task.WhenAll(LoadNewsAsync(), LoadModsAsync());
    }

    private async Task LoadNewsAsync()
    {
        if (!ShowsNews)
            return;
        LoadingNews = true;
        NewsError = null;
        try
        {
            var news = await FeedService.SteamNewsAsync(Game, 8);
            News.Clear();
            foreach (var item in news)
                News.Add(new NewsRow(item, Game.Name));
        }
        catch (Exception ex)
        {
            Log.Info($"News unavailable: {ex.Message}");
            NewsError = "Steam news couldn't be loaded. Check your connection and refresh.";
        }
        finally
        {
            LoadingNews = false;
        }
    }

    private async Task LoadModsAsync()
    {
        if (!ShowsMods)
            return;
        LoadingMods = true;
        ModsError = null;
        try
        {
            var page = await GameBananaClient.For(Game).BrowseAsync(new BrowseQuery(Section.Mods, Sort: BrowseSort.RecentlyUpdated));
            _latestMods = page.Items;
            ShowFreshMods();
        }
        catch (GameBananaException ex)
        {
            Log.Info($"GameBanana feed unavailable: {ex.Message}");
            ModsError = "GameBanana couldn't be reached right now.";
        }
        finally
        {
            LoadingMods = false;
        }
    }

    private void ShowFreshMods()
    {
        var installed = _main.Mods.InstalledSources();
        FreshMods.Clear();
        foreach (var submission in _latestMods.Visible(_showAdult).Take(8))
            FreshMods.Add(new SubmissionCard(submission, GameBananaViewModel.Installed(installed, submission)));
    }

    [RelayCommand]
    private static void OpenNews(NewsRow? row) => Shell.OpenUrl(row?.Item.Url);

    [RelayCommand]
    private static void OpenPost(NewsPostRow? post) => Shell.OpenUrl(post?.Url);

    [RelayCommand]
    private void OpenMod(SubmissionCard? card)
    {
        if (card is null)
            return;
        _main.Navigate("mods");
        _main.Mods.Browse(card.Submission);
    }

    [RelayCommand]
    private void BrowseAll()
    {
        _main.Navigate("mods");
        _main.Mods.Browsing = true;
    }

    [RelayCommand]
    private void Go(string tab) => _main.Navigate(tab);
}
