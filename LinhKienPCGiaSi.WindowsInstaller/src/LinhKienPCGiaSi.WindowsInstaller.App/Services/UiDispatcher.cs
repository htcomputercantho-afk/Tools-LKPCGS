using Microsoft.UI.Dispatching;

namespace LinhKienPCGiaSi.WindowsInstaller.App.Services;

/// <summary>Marshals work onto the UI thread so ViewModels stay free of WinUI types.</summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

public sealed class UiDispatcher : IUiDispatcher
{
    private readonly DispatcherQueue _queue = DispatcherQueue.GetForCurrentThread();

    public void Post(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        if (_queue.HasThreadAccess)
        {
            action();
        }
        else
        {
            _queue.TryEnqueue(() => action());
        }
    }
}
