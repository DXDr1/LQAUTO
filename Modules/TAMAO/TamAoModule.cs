using Avalonia.Controls;
using LQAUTO.Core;

namespace LQAUTO.Modules.TamAo;

public class TamAoModule : IToolModule, IOverlayShutdown
{
    private TamAoView? _view;
    private bool _isRunning;

    public string Name => "TÂM ẢO";

    public bool IsRunning => _isRunning;

    public Control CreateView()
    {
        _view ??= new TamAoView();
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

    public override string ToString()
    {
        return Name;
    }
}
