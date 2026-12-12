using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Eternal.Core.Engine;
using Eternal.Core.Mods;

namespace Eternal.App.ViewModels;

public sealed partial class ModRowViewModel : ObservableObject
{
    private readonly ModsViewModel _owner;

    private bool _syncing;

    public ModRowViewModel(ModItem item, ModsViewModel owner)
    {
        _owner = owner;
        Item = item;
        _syncing = true;
        Enabled = item.Enabled;
        _syncing = false;
        LoadThumbnail();
    }

    public ModItem Item { get; private set; }
    public string Name => Item.Name;
    public string DisplayName => Item.DisplayName;
    public string? Badge => Item.Kind == ModKind.Particle ? "Particles"
        : Item.Type.Equals("hud", StringComparison.OrdinalIgnoreCase) ? "HUD"
        : Item.Type is "" or "Unknown" or "Vpk_Container" ? null : Item.Type;
    public string Meta => Item.Kind == ModKind.Particle || Badge is null ? Files : $"{Badge} · {Files}";
    public string Initials => string.Concat(DisplayName.Split([' ', '_', '-'], StringSplitOptions.RemoveEmptyEntries)
        .Where(w => char.IsLetterOrDigit(w[0])).Take(2).Select(w => char.ToUpperInvariant(w[0])));
    public string Description => string.IsNullOrWhiteSpace(Item.Description)
        || Item.Description.StartsWith("Content from", StringComparison.Ordinal)
        || Item.Description.StartsWith("Content extracted from", StringComparison.Ordinal)
        ? "" : Item.Description;
    public string Files => Item.Kind == ModKind.Particle ? $"{Item.Particles.Count} particle file{(Item.Particles.Count == 1 ? "" : "s")}" : $"{Item.FileCount} file{(Item.FileCount == 1 ? "" : "s")}";
    public string Rank => Item.Priority >= 0 ? (Item.Priority + 1).ToString() : "";
    public bool CanSwitch => !Item.Managed;
    public bool IsManaged => Item.Managed;
    public string SwitchTip => Item.Managed ? "Switched on and off in Config, Hit & Kill Sounds" : "Enable or disable this mod";
    public bool HasIssues => Item.Issues.Count > 0;
    public string IssueText => string.Join("\n\n", Item.Issues.Select(i => i.Message));
    public bool HasConflicts => Item.Wins.Count > 0 || Item.Loses.Count > 0;

    public string ConflictSummary
    {
        get
        {
            var parts = new List<string>();
            var won = Item.Wins.Sum(w => w.Files.Count);
            var lost = Item.Loses.Sum(l => l.Files.Count);
            if (won > 0)
                parts.Add($"wins {won} shared file{(won == 1 ? "" : "s")}");
            if (lost > 0)
                parts.Add($"loses {lost} to {string.Join(", ", Item.Loses.Select(l => _owner.DisplayNameOf(l.Winner)).Distinct())}");
            return string.Join(" · ", parts);
        }
    }

    public IEnumerable<string> ConflictLines =>
        Item.Wins.Select(w => $"Overrides {w.Files.Count} from {_owner.DisplayNameOf(w.Loser)}: {Preview(w.Files)}")
            .Concat(Item.Loses.Select(l => $"{_owner.DisplayNameOf(l.Winner)} overrides {l.Files.Count}: {Preview(l.Files)}"));

    private static string Preview(IReadOnlyList<string> files) =>
        string.Join(", ", files.Take(4)) + (files.Count > 4 ? $" and {files.Count - 4} more" : "");

    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private Bitmap? _thumbnail;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _checked;
    [ObservableProperty] private bool _hasUpdate;

    partial void OnCheckedChanged(bool value) => _owner.Selection.Refresh();

    public string PictureAction => Item.CustomThumbnail ? "Change picture" : Thumbnail is null ? "Add a picture" : "Use my own picture";
    public bool HasCustomPicture => Item.CustomThumbnail;

    partial void OnThumbnailChanged(Bitmap? value) => OnPropertyChanged(nameof(PictureAction));

    partial void OnEnabledChanged(bool value)
    {
        if (!_syncing && value != Item.Enabled && !Item.Managed)
            _owner.SetEnabled(this, value);
    }

    public void Update(ModItem item)
    {
        var thumbChanged = item.Thumbnail != Item.Thumbnail;
        Item = item;
        _syncing = true;
        Enabled = item.Enabled;
        _syncing = false;
        OnPropertyChanged(string.Empty);
        if (thumbChanged)
            LoadThumbnail();
    }

    private async void LoadThumbnail()
    {
        var path = Item.Thumbnail;
        if (path is null)
        {
            Thumbnail = null;
            return;
        }
        var bitmap = await Task.Run(() =>
        {
            try
            {
                using var stream = File.OpenRead(path);
                return Bitmap.DecodeToWidth(stream, 480, BitmapInterpolationMode.MediumQuality);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                return null;
            }
        });
        if (Item.Thumbnail == path)
            Thumbnail = bitmap;
    }
}
