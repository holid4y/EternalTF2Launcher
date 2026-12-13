using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.App.Services;
using Eternal.Core.GameFiles;
using Eternal.Core.Games;
using Eternal.Core.Platform;

namespace Eternal.App.ViewModels;

public sealed partial class CleanupRow(CleanupTarget target) : ObservableObject
{
    public CleanupTarget Target { get; } = target;
    public string Title => Target.Title;
    public string Summary => Target.Summary;
    public string Size => Format.Size(Target.Size);

    [ObservableProperty] private bool _checked = true;
}

public sealed record HealthRow(HealthItem Item)
{
    public bool Good => Item.Level == HealthLevel.Good;
    public bool Warning => Item.Level == HealthLevel.Warning;
    public bool Problem => Item.Level == HealthLevel.Problem;
}

public sealed partial class MaintenanceViewModel(AppServices services, MainViewModel main) : ObservableObject
{
    [ObservableProperty] private IReadOnlyList<HealthRow> _health = [];
    [ObservableProperty] private IReadOnlyList<CleanupRow> _cleanup = [];
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string _cleanupNote = "";

    public bool HasHealth => Health.Count > 0;
    public bool HasCleanup => Cleanup.Count > 0;

    partial void OnHealthChanged(IReadOnlyList<HealthRow> value) => OnPropertyChanged(nameof(HasHealth));
    partial void OnCleanupChanged(IReadOnlyList<CleanupRow> value) => OnPropertyChanged(nameof(HasCleanup));

    private async Task WhileBusy(Func<Task> work)
    {
        Busy = true;
        try
        {
            await work();
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand]
    private Task CheckAsync() => WhileBusy(async () =>
    {
        var game = services.GameInfo;
        var input = new HealthInput(game.ShortName, game.ModDir, services.TfPath, game.Has(GameFeatures.Mods),
            OperatingSystem.IsLinux() ? services.Runtime.Status.WineAvailable : null, services.Preload.Status,
            services.Mods.Items.Sum(i => i.Wins.Count));
        Health = (await Task.Run(() => HealthCheck.Run(input))).Select(i => new HealthRow(i)).ToArray();
    });

    [RelayCommand]
    private Task ScanAsync() => WhileBusy(async () =>
    {
        var paths = services.Paths;
        var targets = await Task.Run(() => Eternal.Core.GameFiles.Cleanup.Find(services.TfPath, paths.LogsDir,
            Path.Combine(paths.LogsDir, "launcher.log"), [paths.ImageCacheDir, paths.PreviewCacheDir]));
        Cleanup = targets.Select(t => new CleanupRow(t)).ToArray();
        CleanupNote = Cleanup.Count == 0 ? "Nothing to clean." : "";
    });

    [RelayCommand]
    private async Task CleanAsync()
    {
        var picked = Cleanup.Where(r => r.Checked).Select(r => r.Target).ToArray();
        if (picked.Length == 0)
            return;
        if (services.GameRunning)
        {
            main.Notify($"Close {services.GameInfo.ShortName} first, it keeps some of these files open.", isError: true);
            return;
        }
        var size = Format.Size(picked.Sum(t => t.Size));
        if (!await main.ConfirmAsync("Clean up", $"Move {size} to the trash? You can restore it from there.", "Move to trash"))
            return;
        await WhileBusy(async () =>
        {
            services.Previews.Stop();
            var result = await Task.Run(() => Eternal.Core.GameFiles.Cleanup.Run(picked, Trash.Move));
            main.Notify(result.Failed == 0
                ? $"Moved {Format.Size(result.Freed)} to the trash."
                : $"Moved {Format.Size(result.Freed)} to the trash. {Format.Plural(result.Failed, "item was", "items were")} in use and stayed.",
                isError: result.Failed > 0);
        });
        await ScanAsync();
    }
}
