using CommunityToolkit.Mvvm.ComponentModel;

namespace Eternal.App.ViewModels;

public abstract class PageViewModel : ObservableObject
{
    private bool _activated;

    public void Activate()
    {
        if (_activated)
        {
            OnReturn();
            return;
        }
        _activated = true;
        OnFirstActivation();
    }

    protected virtual void OnFirstActivation() { }
    protected virtual void OnReturn() { }

    // Stops timers, watchers and subscriptions that would outlive the page.
    public virtual void Close() { }
}
