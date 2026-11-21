using System;
using System.IO;
using System.Text.Json;

namespace LQAUTO.Core.Licensing;

public sealed class AccountSessionStore
{
    private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LQAUTO", "account.session.json");

    public AccountSession? Load()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<AccountSession>(File.ReadAllText(FilePath)) : null; }
        catch { return null; }
    }

    public void Save(string token, string username)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(new AccountSession { Token = token, Username = username }, new JsonSerializerOptions { WriteIndented = true }));
    }

    public void Delete()
    {
        try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
    }

    public static void DeleteLegacyAuthenticationData()
    {
        string roamingRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LQAUTO");
        string localRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LQAUTO");

        string[] legacyFiles =
        {
            Path.Combine(roamingRoot, "license.dat"),
            Path.Combine(roamingRoot, "license.json"),
            Path.Combine(roamingRoot, "license.key"),
            Path.Combine(localRoot, "license.dat"),
            Path.Combine(localRoot, "license.json"),
            Path.Combine(localRoot, "license.key")
        };

        foreach (string file in legacyFiles)
        {
            try { if (File.Exists(file)) File.Delete(file); } catch { }
        }

        foreach (string root in new[] { roamingRoot, localRoot })
        {
            string legacyDirectory = Path.Combine(root, "License");
            try { if (Directory.Exists(legacyDirectory)) Directory.Delete(legacyDirectory, recursive: true); } catch { }
        }
    }
}

public sealed class AccountSession
{
    public string Token { get; set; } = "";
    public string Username { get; set; } = "";
}
