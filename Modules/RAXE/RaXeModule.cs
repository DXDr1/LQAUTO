using Avalonia.Controls;
using LQAUTO.Core;

namespace LQAUTO.Modules.RaXe;

public sealed class RaXeModule : IToolModule
{
    private RaXeView? _view;

    public string Name => "RÃ XE";

    public bool IsRunning => _view?.IsRunning == true;

    public Control CreateView()
    {
        _view ??= new RaXeView();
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

    public override string ToString() => Name;
}
