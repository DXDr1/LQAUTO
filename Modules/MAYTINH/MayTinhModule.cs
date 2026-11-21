using Avalonia.Controls;
using LQAUTO.Core;

namespace LQAUTO.Modules.MayTinh;

public class MayTinhModule : IToolModule, IOverlayShutdown
{
    private MayTinhView? _view;
    private bool _isRunning;

    public string Name => "MÁY TÍNH";

    public bool IsRunning => _isRunning;

    public Control CreateView()
    {
        _view ??= new MayTinhView();
        return _view;
    }

    public bool Start()
    {
        CreateView();

        bool started = _view?.StartModule() == true;
        _isRunning = started;

        return started;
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

    public override string ToString()
    {
        return Name;
    }
}
