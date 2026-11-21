using System.Collections.Generic;
using LQAUTO.Modules.CanhBao;
using LQAUTO.Modules.CauCa;
using LQAUTO.Modules.MayTinh;
using LQAUTO.Modules.Overlays;
using LQAUTO.Modules.RaXe;
using LQAUTO.Modules.RuaDa;
using LQAUTO.Modules.TamAo;

namespace LQAUTO.Core;

public static class ModuleRegistry
{
    public static List<IToolModule> GetModules()
    {
        return new List<IToolModule>
        {
            new OverlaysModule(),
            new CauCaModule(),
            new MayTinhModule(),
            new CanhBaoModule(),
            new TamAoModule(),
            new RuaDaModule(),
            new RaXeModule()
        };
    }
}
