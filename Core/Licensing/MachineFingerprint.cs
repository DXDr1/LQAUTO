using System;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace LQAUTO.Core.Licensing;

public static class MachineFingerprint
{
    public static string GetMachineHash()
    {
        string raw = string.Join("|", new[]
        {
            Environment.MachineName,
            ReadRegistryValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography", "MachineGuid"),
            ReadRegistryValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString"),
            ReadRegistryValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\ComputerName\ComputerName", "ComputerName")
        });

        if (string.IsNullOrWhiteSpace(raw.Replace("|", string.Empty)))
            raw = Environment.MachineName;

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw.ToUpperInvariant()));
        return Convert.ToHexString(hash);
    }

    private static string ReadRegistryValue(string keyName, string valueName)
    {
        try
        {
            object? value = Registry.GetValue(keyName, valueName, null);
            return value?.ToString()?.Trim() ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }
}
