using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Eternal.App.Services;

namespace Eternal.App.ViewModels;

public sealed partial class AudioPreviewViewModel : ObservableObject
{
    private readonly DispatcherTimer _tick;
    private bool _refreshing;

    private readonly PreviewPlayer _player;

    public AudioPreviewViewModel(PreviewPlayer player, string url)
    {
        _player = player;
        Url = url;
        _tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        _tick.Tick += (_, _) => Refresh();
        _player.Changed += OnPreviewChanged;
        Refresh();
    }

    public string Url { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPause))]
    private bool _active;

    [ObservableProperty] private bool _loading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowPause))]
    private bool _paused;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeText))]
    private double _duration;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TimeText))]
    private double _position;

    public bool ShowPause => Active && !Paused;
    public string TimeText => $"{Clock(Position)} / {Clock(Duration)}";

    public static string Clock(double seconds)
    {
        var whole = (int)Math.Max(0, seconds);
        return $"{whole / 60}:{whole % 60:00}";
    }

    [RelayCommand]
    private void PlayPause()
    {
        if (!Active)
            _player.Toggle(Url);
        else if (Paused)
            _player.Resume();
        else
            _player.Pause();
    }

    [RelayCommand]
    private void Stop()
    {
        if (Active)
            _player.Stop();
    }

    partial void OnPositionChanged(double value)
    {
        if (!_refreshing && Active)
            _player.Seek(TimeSpan.FromSeconds(value));
    }

    public void Close()
    {
        _player.Changed -= OnPreviewChanged;
        _tick.Stop();
    }

    private void OnPreviewChanged() => Dispatcher.UIThread.Post(Refresh);

    private void Refresh()
    {
        _refreshing = true;
        Active = _player.PlayingUrl == Url;
        Loading = Active && _player.IsLoading;
        Paused = Active && _player.IsPaused;
        Duration = Active ? _player.Duration.TotalSeconds : 0;
        Position = Active ? _player.Position.TotalSeconds : 0;
        _refreshing = false;
        _tick.IsEnabled = Active && !Paused && !Loading;
    }
}
