using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using LQAUTO.Modules.RuaDa;

namespace LQAUTO.Core;

public sealed class ModuleHotkeyEntry
{
    public bool Enabled { get; set; } = true;
    public string Display { get; set; } = string.Empty;
    public int VirtualKey { get; set; }
    public uint Modifiers { get; set; }
}

public sealed class ModuleHotkeySettings
{
    public Dictionary<string, ModuleHotkeyEntry> Modules { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    private static string FolderPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LQAUTO");
    private static string FilePath => Path.Combine(FolderPath, "module-hotkeys.settings.json");

    public static ModuleHotkeySettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
                return CreateDefault();

            string json = File.ReadAllText(FilePath);
            ModuleHotkeySettings? settings = JsonSerializer.Deserialize<ModuleHotkeySettings>(json);
            settings ??= CreateDefault();
            settings.EnsureDefaults();
            return settings;
        }
        catch
        {
            return CreateDefault();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(FolderPath);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // Không để lỗi quyền ghi config làm crash app.
        }
    }

    public ModuleHotkeyEntry Get(string moduleName)
    {
        EnsureDefaults();
        if (Modules.TryGetValue(moduleName, out ModuleHotkeyEntry? entry))
            return entry;

        entry = BuildDefault(moduleName, Modules.Count + 1);
        Modules[moduleName] = entry;
        return entry;
    }

    public void Set(string moduleName, ModuleHotkeyEntry entry)
    {
        Modules[moduleName] = entry;
        Save();
    }

    public void EnsureDefaults()
    {
        Ensure("OVERLAY", 0x70, "CTRL + F1");
        Ensure("CÂU CÁ", 0x71, "CTRL + F2");
        Ensure("MÁY TÍNH", 0x72, "CTRL + F3");
        Ensure("CẢNH BÁO", 0x73, "CTRL + F4");
        Ensure("TÂM ẢO", 0x74, "CTRL + F5");
        Ensure("RỬA ĐÁ", 0x75, "CTRL + F6");
    }

    private void Ensure(string name, int vk, string display)
    {
        if (!Modules.ContainsKey(name))
        {
            Modules[name] = new ModuleHotkeyEntry
            {
                Enabled = true,
                Display = display,
                VirtualKey = vk,
                Modifiers = RuaDaHotkeyService.ModControl
            };
        }
    }

    private static ModuleHotkeySettings CreateDefault()
    {
        ModuleHotkeySettings settings = new();
        settings.EnsureDefaults();
        return settings;
    }

    private static ModuleHotkeyEntry BuildDefault(string moduleName, int index)
    {
        int fKey = Math.Clamp(index, 1, 12);
        return new ModuleHotkeyEntry
        {
            Enabled = true,
            Display = $"CTRL + F{fKey}",
            VirtualKey = 0x6F + fKey,
            Modifiers = RuaDaHotkeyService.ModControl
        };
    }
}
