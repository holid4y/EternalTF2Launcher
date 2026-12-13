using Avalonia.Input;
using CommunityToolkit.Mvvm.Input;
using Eternal.Core.Settings;

namespace Eternal.App.ViewModels;

public sealed partial class ConfigViewModel
{
    private void LoadBinds()
    {
        Binds.Clear();
        foreach (var bind in _services.Game.Settings.Binds)
            Binds.Add(new BindRowViewModel(bind, SaveBinds));
    }

    private void SaveBinds() => _services.Game.Settings.SetBinds(RowsToSave());

    private IEnumerable<KeyBind> RowsToSave() => Binds.Select(b => b.ToBind()).Where(b => b.Key.Length > 0 || b.Command.Length > 0);

    private bool RowsShowSavedBinds()
    {
        var saved = _services.Game.Settings.Binds;
        var shown = RowsToSave().ToList();
        return saved.Count == shown.Count
            && saved.Zip(shown).All(p => p.First.Key == p.Second.Key && p.First.Command == p.Second.Command && p.First.Label == p.Second.Label);
    }

    [RelayCommand]
    private void AddBind()
    {
        var row = new BindRowViewModel(new KeyBind(), SaveBinds);
        Binds.Add(row);
        row.Capturing = true;
    }

    [RelayCommand]
    private void RemoveBind(BindRowViewModel? row)
    {
        if (row is null)
            return;
        Binds.Remove(row);
        SaveBinds();
    }

    [RelayCommand]
    private void CaptureKey(BindRowViewModel? row)
    {
        foreach (var other in Binds)
            other.Capturing = false;
        if (row is not null)
            row.Capturing = true;
    }

    public bool HandleCapture(Key key, MouseButton? mouse = null, int wheel = 0)
    {
        var row = Binds.FirstOrDefault(b => b.Capturing);
        if (row is null)
            return false;
        if (key == Key.Escape && mouse is null && wheel == 0)
        {
            row.Capturing = false;
            return true;
        }
        var name = wheel != 0 ? (wheel > 0 ? "mwheelup" : "mwheeldown") : mouse is { } m ? SourceKeys.FromMouse(m) : SourceKeys.FromKey(key);
        if (name is null)
            return true;
        row.Key = name;
        row.Capturing = false;
        return true;
    }
}
