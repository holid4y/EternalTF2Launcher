using CommunityToolkit.Mvvm.ComponentModel;

namespace Eternal.App.ViewModels;

public sealed partial class TabViewModel(string id, string title, PageViewModel page) : ObservableObject
{
    public string Id { get; } = id;
    public string Title { get; } = title;
    public PageViewModel Page { get; } = page;

    [ObservableProperty] private bool _hasAlert;
}
