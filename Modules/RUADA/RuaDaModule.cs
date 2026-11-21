using Avalonia.Controls;
using LQAUTO.Core;

namespace LQAUTO.Modules.RuaDa;

public sealed class RuaDaModule : IToolModule, IOverlayShutdown
{
    private RuaDaView? _view;

    public string Name => "RỬA ĐÁ";

    public bool IsRunning => _view?.IsRunning == true;

    public Control CreateView()
    {
        _view ??= new RuaDaView();
        return _view;
    }

    public bool Start()
    {
        CreateView();
        return _view?.StartFromModuleToggle() == true;
    }

    public void Stop()
    {
        _view?.StopFromModuleToggle();
    }

    public void ShutdownOverlay()
    {
        _view?.ShutdownOverlay();
    }

    public override string ToString() => Name;
}
