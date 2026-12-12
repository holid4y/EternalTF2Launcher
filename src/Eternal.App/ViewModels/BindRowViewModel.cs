using CommunityToolkit.Mvvm.ComponentModel;
using Eternal.Core.Settings;

namespace Eternal.App.ViewModels;

public sealed partial class BindRowViewModel : ObservableObject
{
    private readonly Action _changed;

    public BindRowViewModel(KeyBind bind, Action changed)
    {
        _changed = changed;
        _key = bind.Key;
        _command = bind.Command;
        _label = bind.Label ?? "";
    }

    [ObservableProperty] private string _key;
    [ObservableProperty] private string _command;
    [ObservableProperty] private string _label;
    [ObservableProperty] private bool _capturing;

    public bool IsValid => ManagedBlock.IsValidBind(ToBind());
    public string KeyText => Capturing ? "Press a key…" : string.IsNullOrEmpty(Key) ? "Set key" : Key.ToUpperInvariant();

    partial void OnKeyChanged(string value) => Changed();
    partial void OnCommandChanged(string value) => Changed();
    partial void OnLabelChanged(string value) => Changed();
    partial void OnCapturingChanged(bool value) => OnPropertyChanged(nameof(KeyText));

    private void Changed()
    {
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(KeyText));
        _changed();
    }

    public KeyBind ToBind() => new() { Key = Key, Command = Command, Label = string.IsNullOrWhiteSpace(Label) ? null : Label };
}
