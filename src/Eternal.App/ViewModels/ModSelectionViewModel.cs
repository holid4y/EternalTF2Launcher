using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.Core.Logging;
using Eternal.Core.Mods;

namespace Eternal.App.ViewModels;

// Mods ticked in the library, changed or deleted together so the game folder is rebuilt once.
public sealed partial class ModSelectionViewModel(ModsViewModel owner, ModLibrary mods, IDialogs dialogs) : ObservableObject
{
    private const int NamesShown = 5;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleLabel))]
    private bool _active;

    public string ToggleLabel => Active ? "Done" : "Select";

    public int Count => Picked().Count;
    public bool Any => Count > 0;
    public string CountText => Count == 0 ? "Tick the mods to change" : $"{Format.Plural(Count, "mod", "mods")} selected";
    public string DeleteLabel => $"Delete ({Count})";

    public static string RemovalPrompt(IReadOnlyList<string> names)
    {
        var listed = string.Join(", ", names.Take(NamesShown));
        var rest = names.Count > NamesShown ? $" and {names.Count - NamesShown} more" : "";
        return $"Delete {Format.Plural(names.Count, "mod", "mods")} from your library: {listed}{rest}? The original files you imported are not touched.";
    }

    internal void Refresh()
    {
        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(Any));
        OnPropertyChanged(nameof(CountText));
        OnPropertyChanged(nameof(DeleteLabel));
    }

    partial void OnActiveChanged(bool value)
    {
        if (!value)
            Clear();
    }

    private List<ModRowViewModel> Picked() => owner.Rows.Where(r => r.Checked && r.CanSwitch).ToList();

    [RelayCommand]
    private void Toggle() => Active = !Active;

    [RelayCommand]
    private void All()
    {
        foreach (var row in owner.Visible.Where(r => r.CanSwitch))
            row.Checked = true;
    }

    [RelayCommand]
    private void Clear()
    {
        foreach (var row in owner.Rows)
            row.Checked = false;
    }

    [RelayCommand]
    private void Enable() => Switch(true);

    [RelayCommand]
    private void Disable() => Switch(false);

    private void Switch(bool enabled) => mods.SetEnabled(Picked().Select(r => (r.Name, r.Item.Kind)).ToList(), enabled);

    [RelayCommand]
    private async Task DeleteAsync()
    {
        var picked = Picked();
        if (picked.Count == 0 || !await dialogs.ConfirmAsync("Delete mods", RemovalPrompt(picked.Select(r => r.DisplayName).ToList()), "Delete", danger: true))
            return;
        Log.Info($"Removing {picked.Count} mods: {string.Join(", ", picked.Select(r => r.Name))}");
        var result = await mods.RemoveAsync(picked.Select(r => r.Item).ToList());
        if (!result.Success)
            await dialogs.AlertAsync("Couldn't delete", result.ErrorSummary);
        else
            Active = false;
    }
}
