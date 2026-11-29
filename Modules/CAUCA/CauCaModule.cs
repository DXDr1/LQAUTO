using Avalonia.Controls;
using LQAUTO.Core;

namespace LQAUTO.Modules.CauCa;

public class CauCaModule : IToolModule
{
    private CauCaView? _view;

    public string Name => "CÂU CÁ";

    public bool IsRunning => _view?.IsModuleEnabled == true;

    public Control CreateView()
    {
        _view ??= new CauCaView();
        return _view;
    }

    public bool Start()
    {
        CreateView();
        return _view?.StartScanningFromModuleToggle() == true;
    }

    public void Stop()
    {
        _view?.StopScanningFromModuleToggle();
    }

    public override string ToString()
    {
        return Name;
    }
}
