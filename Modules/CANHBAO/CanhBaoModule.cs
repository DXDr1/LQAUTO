using Avalonia.Controls;
using LQAUTO.Core;

namespace LQAUTO.Modules.CanhBao;

public class CanhBaoModule : IToolModule, IOverlayShutdown
{
    private CanhBaoView? _view;
    private bool _isRunning;

    public string Name => "CẢNH BÁO";

    public bool IsRunning => _isRunning;

    public Control CreateView()
    {
        _view ??= new CanhBaoView();
        return _view;
    }

    public bool Start()
    {
        CreateView();

        bool started = _view?.SetModuleStatus(true) == true;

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
