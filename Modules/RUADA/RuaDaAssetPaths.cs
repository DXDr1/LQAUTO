using System;
using System.IO;

namespace LQAUTO.Modules.RuaDa;

public static class RuaDaAssetPaths
{
    public static string ModuleFolder => Path.Combine(AppContext.BaseDirectory, "Modules", "RUADA");
    public static string StopTemplateFolder => Path.Combine(ModuleFolder, "Templates", "STOP");
    public static string SoundFolder => Path.Combine(ModuleFolder, "Sounds");

    public static void EnsureFolders()
    {
        Directory.CreateDirectory(StopTemplateFolder);
        Directory.CreateDirectory(SoundFolder);
    }
}
