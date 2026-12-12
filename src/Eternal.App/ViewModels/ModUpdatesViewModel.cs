using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.App.Services;
using Eternal.Core.GameBanana;
using Eternal.Core.Mods;

namespace Eternal.App.ViewModels;

// Newer files on GameBanana for library mods. Nothing is replaced until the player confirms.
public sealed partial class ModUpdatesViewModel(AppServices services, ModsViewModel owner, IDialogs dialogs) : ObservableObject
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromHours(6);
    private DateTimeOffset _checkedAt = DateTimeOffset.MinValue;
    private CancellationTokenSource? _check;

    public IReadOnlyList<ModUpdate> Found { get; private set; } = [];

    [ObservableProperty] private bool _checking;

    public bool Any => Found.Count > 0;
    public string CountText => $"{Format.Plural(Found.Count, "mod has", "mods have")} a newer file on GameBanana";

    public ModUpdate? For(ModRowViewModel row) => Found.FirstOrDefault(u => u.ModName == row.Name && u.Kind == row.Item.Kind);

    public void CheckIfDue()
    {
        if (!Checking && DateTimeOffset.UtcNow - _checkedAt >= CheckEvery)
            _ = CheckAsync();
    }

    public void Close() => _check?.Cancel();

    [RelayCommand]
    private async Task CheckAsync()
    {
        _check?.Cancel();
        var check = _check = new CancellationTokenSource();
        Checking = true;
        try
        {
            var client = GameBananaClient.For(services.GameInfo);
            var showAdult = services.Launcher.Settings.GameBanana.ShowAdult;
            var found = await ModUpdates.CheckAsync(services.Mods.State.Order.ToList(), client.DetailsAsync, check.Token);
            _checkedAt = DateTimeOffset.UtcNow;
            Show(found.Where(u => showAdult || !u.Submission.Adult).ToList());
        }
        catch (OperationCanceledException) when (check.IsCancellationRequested)
        {
        }
        finally
        {
            if (_check == check)
                Checking = false;
        }
    }

    [RelayCommand]
    private async Task UpdateAsync(ModRowViewModel? row)
    {
        if (row is null || For(row) is not { } update)
            return;
        if (!await dialogs.ConfirmAsync("Update mod",
                $"Replace {row.DisplayName} with {update.File.Name} ({Format.Size(update.File.Size)}), added {update.File.Added.LocalDateTime:d}? Its place in your list and its switch stay as they are.",
                "Update"))
            return;
        await InstallAsync([update]);
    }

    [RelayCommand]
    private async Task UpdateAllAsync()
    {
        var updates = Found.ToList();
        if (updates.Count == 0 || !await dialogs.ConfirmAsync("Update mods",
                $"Download the newer files of {string.Join(", ", updates.Take(5).Select(u => u.ModName))}{(updates.Count > 5 ? $" and {updates.Count - 5} more" : "")}? Their places in your list and their switches stay as they are.",
                $"Update {updates.Count}"))
            return;
        await InstallAsync(updates);
    }

    private async Task InstallAsync(IReadOnlyList<ModUpdate> updates)
    {
        var plan = updates.Select(u => new SharedModPlan(u.ModName, u.Kind, u.Submission.SourcePrefix + u.File.Id, null)).ToList();
        var problems = await owner.InstallSharedAsync(plan, null, CancellationToken.None);
        var failed = problems.Count;
        Show(Found.Where(u => !updates.Contains(u) || problems.Any(p => p.StartsWith(u.ModName + ":", StringComparison.Ordinal))).ToList());
        if (failed == 0)
            owner.Notify(updates.Count == 1 ? $"Updated {updates[0].ModName}." : $"Updated {updates.Count} mods.");
        else
            await dialogs.AlertAsync("Some updates didn't install", string.Join("\n", problems.Take(10)));
    }

    private void Show(IReadOnlyList<ModUpdate> found)
    {
        Found = found;
        OnPropertyChanged(nameof(Found));
        OnPropertyChanged(nameof(Any));
        OnPropertyChanged(nameof(CountText));
        owner.ShowUpdates();
    }
}
