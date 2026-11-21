using Avalonia.Controls;
using LQAUTO.Core;

namespace LQAUTO.Modules.Overlays;

public sealed class OverlaysModule : IToolModule, IOverlayShutdown
{
    private OverlaysView? _view;
    private bool _isRunning;

    public string Name => "OVERLAY";
    public bool IsRunning => _isRunning;

    public Control CreateView()
    {
        _view ??= new OverlaysView();
        return _view;
    }

    public bool Start()
    {
        CreateView();
        _isRunning = true;
        _view?.SetModuleStatus(true);
        return true;
    }

    public void Stop()
    {
        _isRunning = false;
        _view?.SetModuleStatus(false);
    }


    public void ShutdownOverlay()
    {
        _view?.ShutdownOverlay();
    }

    public override string ToString() => Name;
}
