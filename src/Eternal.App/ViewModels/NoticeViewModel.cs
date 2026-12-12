using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Eternal.App.ViewModels;

public sealed partial class NoticeViewModel : ObservableObject, IHoldable
{
    private readonly Action<NoticeViewModel> _dismiss;
    private readonly Countdown _countdown;

    public NoticeViewModel(string message, bool isError, Action<NoticeViewModel> dismiss)
    {
        Message = message;
        IsError = isError;
        _dismiss = dismiss;
        _countdown = new Countdown(Countdown.ToRead(message, isError), Dismiss);
    }

    public string Message { get; }
    public bool IsError { get; }

    public bool Held { set => _countdown.Held = value; }

    [RelayCommand]
    private void Dismiss()
    {
        _countdown.Stop();
        _dismiss(this);
    }
}

public enum PlayState { Ready, Preparing, Starting, Running, Unavailable }
