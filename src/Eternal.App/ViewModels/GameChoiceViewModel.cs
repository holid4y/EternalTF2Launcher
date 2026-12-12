using CommunityToolkit.Mvvm.ComponentModel;
using Eternal.Core.Games;

namespace Eternal.App.ViewModels;

public sealed partial class GameChoiceViewModel(GameDefinition game, bool installed, bool isCurrent) : ObservableObject
{
    public GameDefinition Game { get; } = game;
    public bool Installed { get; } = installed;
    public bool IsCurrent { get; } = isCurrent;
    public string Name => Game.Name;
    public string AccessibleName => IsCurrent ? $"{Game.Name}, selected" : Installed ? Game.Name : $"{Game.Name}, not installed. Opens its Steam page";

    [ObservableProperty] private Avalonia.Media.Imaging.Bitmap? _logo;
}
