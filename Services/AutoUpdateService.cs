using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using LQAUTO;

namespace LQAUTO.Services;

public static class AutoUpdateService
{
    private const string VersionManifestUrl = "https://github.com/DXDr1/LQAUTO/releases/latest/download/version.json";
    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "LQAUTO",
        "auto-update.log");

    private static readonly HttpClient Http = CreateHttpClient();
    private static bool _isChecking;

    public static Task<bool> CheckBeforeStartAsync()
    {
        return CheckBeforeStartAsync(null);
    }

    public static async Task<bool> CheckBeforeStartAsync(IProgress<UpdateProgressInfo>? progress)
    {
        if (_isChecking)
            return false;

        _isChecking = true;

        try
        {
            Log("==== AUTO UPDATE CHECK START ====");
            Log("Manifest URL: " + VersionManifestUrl);

            UpdateManifest? manifest = await GetLatestManifestAsync();
            if (manifest is null)
            {
                Log("No manifest. Skip update.");
                return false;
            }

            Log($"Manifest version='{manifest.Version}', installerUrl='{manifest.InstallerUrl}', patchInstallerUrl='{manifest.PatchInstallerUrl}', packageUrl='{manifest.PackageUrl}', files={manifest.Files.Count}");

            if (string.IsNullOrWhiteSpace(manifest.Version))
            {
                Log("Manifest missing version. Skip update.");
                return false;
            }

            Version current = GetCurrentVersion();
            if (!Version.TryParse(NormalizeVersion(manifest.Version), out Version? latest))
            {
                Log("Cannot parse remote version: " + manifest.Version);
                return false;
            }

            Log($"Current={current}, Latest={latest}");

            if (latest <= current)
            {
                Log("No newer version. Skip update.");
                return false;
            }

            Report(
                progress,
                $"PHIÊN BẢN {current.ToString(3)}  →  {latest.ToString(3)}",
                "Có bản cập nhật mới",
                "Chuẩn bị tải patch ZIP...",
                0,
                true);

            if (!string.IsNullOrWhiteSpace(manifest.PatchInstallerUrl))
            {
                try
                {
                    string patchInstallerPath = await DownloadPatchInstallerAsync(manifest, progress, current, latest);
                    Log("Patch installer downloaded: " + patchInstallerPath);

                    Report(
                        progress,
                        $"PHIÊN BẢN {current.ToString(3)}  →  {latest.ToString(3)}",
                        "Đang chuẩn bị áp dụng patch...",
                        "Ứng dụng sẽ tự đóng và mở lại sau khi hoàn tất.",
                        100,
                        false);

                    await Task.Delay(900);

                    StartSilentInstallerAndRelaunch(patchInstallerPath);
                    Log("Patch installer command started. App will exit now.");

                    return true;
                }
                catch (Exception ex) when (manifest.Files.Count > 0 || !string.IsNullOrWhiteSpace(manifest.InstallerUrl))
                {
                    Log("PATCH INSTALLER FAILED, falling back to legacy patch/setup: " + ex);
                }
            }

            if (manifest.Files.Count > 0)
            {
                try
                {
                    PatchUpdatePlan patchPlan = await DownloadPatchFilesAsync(manifest, progress, current, latest);
                    if (patchPlan.FileCount > 0)
                    {
                        Log($"Patch downloaded: files={patchPlan.FileCount}, bytes={patchPlan.TotalBytes}, staging={patchPlan.StagingDir}");

                        Report(
                            progress,
                            $"PHIÊN BẢN {current.ToString(3)}  →  {latest.ToString(3)}",
                            "Chuẩn bị áp dụng bản cập nhật...",
                            "Cửa sổ tiến độ patch sẽ tiếp tục hiển thị sau khi ứng dụng đóng.",
                            0,
                            true);

                        await Task.Delay(900);

                        StartPatchApplyAndRelaunch(patchPlan);
                        Log("Patch apply command started. App will exit now.");

                        return true;
                    }

                    Log("Patch manifest matched local files. No update needed.");
                    return false;
                }
                catch (Exception ex) when (!string.IsNullOrWhiteSpace(manifest.InstallerUrl))
                {
                    Log("PATCH UPDATE FAILED, falling back to installer: " + ex);
                }
            }

            if (string.IsNullOrWhiteSpace(manifest.InstallerUrl))
            {
                Log("Manifest has no installerUrl fallback. Skip update.");
                return false;
            }

            string installerPath = await DownloadInstallerAsync(manifest, progress, current, latest);
            Log("Installer downloaded: " + installerPath);

            Report(
                progress,
                $"PHIÊN BẢN {current.ToString(3)}  →  {latest.ToString(3)}",
                "Đang cài đặt bản cập nhật...",
                "Ứng dụng sẽ tự đóng và mở lại sau khi cài xong.",
                100,
                false);

            await Task.Delay(900);

            StartSilentInstallerAndRelaunch(installerPath);
            Log("Installer command started. App will exit now.");

            return true;
        }
        catch (Exception ex)
        {
            Report(
                progress,
                "Không thể cập nhật",
                "Cập nhật thất bại",
                "Ứng dụng sẽ tiếp tục mở bản hiện tại. Chi tiết nằm trong auto-update.log.",
                0,
                false);

            Log("AUTO UPDATE FAILED: " + ex);
            await Task.Delay(progress is null ? 0 : 1800);
            return false;
        }
        finally
        {
            _isChecking = false;
        }
    }

    private static HttpClient CreateHttpClient()
    {
        HttpClient client = new()
        {
            Timeout = TimeSpan.FromSeconds(20)
        };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("LQAUTO-AutoUpdater/1.0");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/json, text/plain, */*");
        client.DefaultRequestHeaders.CacheControl = new System.Net.Http.Headers.CacheControlHeaderValue
        {
            NoCache = true,
            NoStore = true
        };

        return client;
    }

    private static async Task<UpdateManifest?> GetLatestManifestAsync()
    {
        string url = VersionManifestUrl + "?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using HttpResponseMessage response = await Http.GetAsync(url);
        Log($"Manifest HTTP {(int)response.StatusCode} {response.ReasonPhrase}");

        if (!response.IsSuccessStatusCode)
            return null;

        string json = await response.Content.ReadAsStringAsync();
        json = TrimBomAndGarbage(json);
        Log("Manifest raw prefix: " + (json.Length > 120 ? json[..120] : json).ReplaceLineEndings(" "));

        UpdateManifest? manifest = JsonSerializer.Deserialize<UpdateManifest>(json, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        if (manifest is not null && manifest.Files is null)
            manifest.Files = new List<UpdateFile>();
        if (manifest is not null && manifest.DeletedFiles is null)
            manifest.DeletedFiles = new List<string>();

        return manifest;
    }

    private static Version GetCurrentVersion()
    {
        string? infoVersion = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        string versionText = infoVersion
            ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString()
            ?? "0.0.0";

        int plusIndex = versionText.IndexOf('+');
        if (plusIndex >= 0)
            versionText = versionText[..plusIndex];

        Version result = Version.TryParse(NormalizeVersion(versionText), out Version? version)
            ? version
            : new Version(0, 0, 0);

        Log($"Assembly informational version='{versionText}', parsed='{result}'");
        return result;
    }

    private static string NormalizeVersion(string version)
    {
        version = TrimBomAndGarbage(version).Trim().TrimStart('v', 'V');

        int dashIndex = version.IndexOf('-');
        if (dashIndex >= 0)
            version = version[..dashIndex];

        string[] parts = version.Split('.', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1)
            return version + ".0.0";
        if (parts.Length == 2)
            return version + ".0";
        if (parts.Length > 4)
            return string.Join('.', parts[..4]);

        return version;
    }

    private static string TrimBomAndGarbage(string text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        text = text.Trim();
        text = text.TrimStart('\uFEFF');

        int jsonStart = text.IndexOf('{');
        if (jsonStart > 0)
            text = text[jsonStart..];

        return text.Trim();
    }

    private static async Task<string> DownloadInstallerAsync(
        UpdateManifest manifest,
        IProgress<UpdateProgressInfo>? progress,
        Version current,
        Version latest)
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "LQAUTO", "Updates", NormalizeVersion(manifest.Version));
        Directory.CreateDirectory(tempRoot);

        string installerPath = Path.Combine(tempRoot, "LQAUTO-Setup.exe");
        if (File.Exists(installerPath))
            File.Delete(installerPath);

        string url = manifest.InstallerUrl.Trim() + "?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using HttpResponseMessage response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        Log($"Installer HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
        response.EnsureSuccessStatusCode();

        long? totalBytes = response.Content.Headers.ContentLength;
        await using Stream source = await response.Content.ReadAsStreamAsync();
        await using FileStream file = File.Create(installerPath);

        byte[] buffer = new byte[1024 * 128];
        long downloaded = 0;
        int read;

        while ((read = await source.ReadAsync(buffer)) > 0)
        {
            await file.WriteAsync(buffer.AsMemory(0, read));
            downloaded += read;

            if (totalBytes is > 0)
            {
                double percent = Math.Clamp(downloaded * 100.0 / totalBytes.Value, 0, 100);
                Report(
                    progress,
                    $"VER {current.ToString(3)}  →  {latest.ToString(3)}",
                    "Đang tải bản cập nhật...",
                    $"{FormatBytes(downloaded)} / {FormatBytes(totalBytes.Value)}",
                    percent,
                    false);
            }
            else
            {
                Report(
                    progress,
                    $"VER {current.ToString(3)}  →  {latest.ToString(3)}",
                    "Đang tải bản cập nhật...",
                    $"Đã tải {FormatBytes(downloaded)}",
                    0,
                    true);
            }
        }

        FileInfo info = new(installerPath);
        Log($"Installer size={info.Length} bytes");

        if (info.Length < 1024 * 1024)
            throw new InvalidDataException("Downloaded installer is too small. URL may be wrong.");

        return installerPath;
    }

    private static async Task<string> DownloadPatchInstallerAsync(
        UpdateManifest manifest,
        IProgress<UpdateProgressInfo>? progress,
        Version current,
        Version latest)
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "LQAUTO", "Updates", NormalizeVersion(manifest.Version));
        Directory.CreateDirectory(tempRoot);

        string installerPath = Path.Combine(tempRoot, "LQAUTO-Patch.exe");
        if (File.Exists(installerPath))
            File.Delete(installerPath);

        string url = manifest.PatchInstallerUrl.Trim() + "?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using HttpResponseMessage response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        Log($"Patch installer HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
        response.EnsureSuccessStatusCode();

        long? totalBytes = response.Content.Headers.ContentLength;
        await using Stream source = await response.Content.ReadAsStreamAsync();
        await using FileStream file = File.Create(installerPath);

        byte[] buffer = new byte[1024 * 128];
        long downloaded = 0;
        int read;

        while ((read = await source.ReadAsync(buffer)) > 0)
        {
            await file.WriteAsync(buffer.AsMemory(0, read));
            downloaded += read;

            if (totalBytes is > 0)
            {
                double percent = Math.Clamp(downloaded * 100.0 / totalBytes.Value, 0, 100);
                Report(
                    progress,
                    $"PHIÊN BẢN {current.ToString(3)}  →  {latest.ToString(3)}",
                    "Đang tải patch...",
                    $"{FormatBytes(downloaded)} / {FormatBytes(totalBytes.Value)}",
                    percent,
                    false);
            }
            else
            {
                Report(
                    progress,
                    $"PHIÊN BẢN {current.ToString(3)}  →  {latest.ToString(3)}",
                    "Đang tải patch...",
                    $"Đã tải {FormatBytes(downloaded)}",
                    0,
                    true);
            }
        }

        FileInfo info = new(installerPath);
        Log($"Patch installer size={info.Length} bytes");

        if (info.Length < 32 * 1024)
            throw new InvalidDataException("Downloaded patch installer is too small. URL may be wrong.");

        if (manifest.PatchInstallerSize > 0 && info.Length != manifest.PatchInstallerSize)
            throw new InvalidDataException("Downloaded patch installer size mismatch.");

        if (!string.IsNullOrWhiteSpace(manifest.PatchInstallerSha256))
        {
            string actualHash = await ComputeSha256Async(installerPath);
            if (!string.Equals(actualHash, manifest.PatchInstallerSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Downloaded patch installer hash mismatch.");
        }

        return installerPath;
    }

    private static async Task<PatchUpdatePlan> DownloadPatchFilesAsync(
        UpdateManifest manifest,
        IProgress<UpdateProgressInfo>? progress,
        Version current,
        Version latest)
    {
        string currentExe = Environment.ProcessPath ?? Assembly.GetExecutingAssembly().Location;
        string currentDir = Path.GetDirectoryName(currentExe) ?? AppContext.BaseDirectory;
        string tempRoot = Path.Combine(Path.GetTempPath(), "LQAUTO", "PatchUpdates", NormalizeVersion(manifest.Version));
        string stagingDir = Path.Combine(tempRoot, "staging");

        if (Directory.Exists(stagingDir))
            Directory.Delete(stagingDir, recursive: true);

        Directory.CreateDirectory(stagingDir);

        List<UpdateFile> changedFiles = new();
        long expectedBytes = 0;

        foreach (UpdateFile file in manifest.Files)
        {
            string relativePath = NormalizeRelativePath(file.Path);
            string localPath = GetSafeChildPath(currentDir, relativePath);

            if (!await IsFileCurrentAsync(localPath, file.Sha256))
            {
                changedFiles.Add(file);
                expectedBytes += Math.Max(0, file.Size);
            }
        }

        string deleteListPath = Path.Combine(tempRoot, "deleted-files.txt");
        List<string> deletedFiles = manifest.DeletedFiles
            .Select(NormalizeRelativePath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        await File.WriteAllLinesAsync(deleteListPath, deletedFiles);

        if (changedFiles.Count == 0)
            return new PatchUpdatePlan(stagingDir, currentDir, currentExe, deleteListPath, deletedFiles.Count, 0);

        string? packagePatchAssetDir = null;
        string packageUrl = BuildPackageUrl(manifest);

        if (!string.IsNullOrWhiteSpace(packageUrl))
        {
            packagePatchAssetDir = await DownloadAndExtractPackageAsync(manifest, packageUrl, tempRoot, progress, current, latest);
        }

        long downloadedBytes = 0;
        int downloadedFiles = 0;

        foreach (UpdateFile file in changedFiles)
        {
            string relativePath = NormalizeRelativePath(file.Path);
            string targetPath = GetSafeChildPath(stagingDir, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);

            if (!string.IsNullOrWhiteSpace(packagePatchAssetDir))
            {
                string assetName = string.IsNullOrWhiteSpace(file.AssetName)
                    ? GetPatchAssetName(file.Path)
                    : file.AssetName.Trim();
                string packageAssetPath = GetSafeChildPath(packagePatchAssetDir, assetName);

                if (!File.Exists(packageAssetPath))
                    throw new FileNotFoundException("Package missing patch asset: " + assetName, packageAssetPath);

                File.Copy(packageAssetPath, targetPath, overwrite: true);

                string packageHash = await ComputeSha256Async(targetPath);
                if (!string.Equals(packageHash, file.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Package patch file hash mismatch: {relativePath}");

                downloadedBytes += Math.Max(0, file.Size);
                downloadedFiles++;

                double percent = expectedBytes > 0
                    ? Math.Clamp(downloadedBytes * 100.0 / expectedBytes, 0, 100)
                    : 100;

                Report(
                    progress,
                    $"VER {current.ToString(3)}  →  {latest.ToString(3)}",
                    "Đang chuẩn bị patch...",
                    $"{downloadedFiles}/{changedFiles.Count}  {relativePath}",
                    percent,
                    false);

                continue;
            }

            string url = BuildPatchFileUrl(manifest, file);
            Log($"Patch file download: {relativePath} <- {url}");

            using HttpResponseMessage response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
            Log($"Patch file HTTP {(int)response.StatusCode} {response.ReasonPhrase}: {relativePath}");
            response.EnsureSuccessStatusCode();

            long? contentLength = response.Content.Headers.ContentLength;
            await using Stream source = await response.Content.ReadAsStreamAsync();
            await using FileStream output = File.Create(targetPath);

            byte[] buffer = new byte[1024 * 128];
            long fileBytes = 0;
            int read;

            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read));
                fileBytes += read;
                downloadedBytes += read;

                double percent = expectedBytes > 0
                    ? Math.Clamp(downloadedBytes * 100.0 / expectedBytes, 0, 100)
                    : 0;

                Report(
                    progress,
                    $"PHIÊN BẢN {current.ToString(3)}  →  {latest.ToString(3)}",
                    "Đang tải patch...",
                    $"{downloadedFiles + 1}/{changedFiles.Count}  {relativePath}  {FormatBytes(downloadedBytes)} / {FormatBytes(expectedBytes)}",
                    percent,
                    expectedBytes <= 0);
            }

            if (contentLength is > 0 && fileBytes != contentLength.Value)
                throw new InvalidDataException($"Patch file size mismatch: {relativePath}");

            string actualHash = await ComputeSha256Async(targetPath);
            if (!string.Equals(actualHash, file.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Patch file hash mismatch: {relativePath}");

            downloadedFiles++;
        }

        return new PatchUpdatePlan(stagingDir, currentDir, currentExe, deleteListPath, downloadedFiles + deletedFiles.Count, downloadedBytes);
    }

    private static async Task<string> DownloadAndExtractPackageAsync(
        UpdateManifest manifest,
        string packageUrl,
        string tempRoot,
        IProgress<UpdateProgressInfo>? progress,
        Version current,
        Version latest)
    {
        string packageDir = Path.Combine(tempRoot, "package");
        string packagePath = Path.Combine(tempRoot, "release.zip");

        if (Directory.Exists(packageDir))
            Directory.Delete(packageDir, recursive: true);

        Directory.CreateDirectory(packageDir);

        if (File.Exists(packagePath))
            File.Delete(packagePath);

        string url = packageUrl.Trim() + "?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Log("Release package download: " + url);

        using HttpResponseMessage response = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
        Log($"Release package HTTP {(int)response.StatusCode} {response.ReasonPhrase}");
        response.EnsureSuccessStatusCode();

        long? totalBytes = response.Content.Headers.ContentLength;
        await using Stream source = await response.Content.ReadAsStreamAsync();
        await using (FileStream output = File.Create(packagePath))
        {
            byte[] buffer = new byte[1024 * 256];
            long downloaded = 0;
            int read;

            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read));
                downloaded += read;

                double percent = totalBytes is > 0
                    ? Math.Clamp(downloaded * 100.0 / totalBytes.Value, 0, 100)
                    : 0;

                Report(
                    progress,
                    $"VER {current.ToString(3)}  →  {latest.ToString(3)}",
                    "Đang tải gói cập nhật...",
                    totalBytes is > 0
                        ? $"{FormatBytes(downloaded)} / {FormatBytes(totalBytes.Value)}"
                        : $"Đã tải {FormatBytes(downloaded)}",
                    percent,
                    totalBytes is not > 0);
            }
        }

        FileInfo packageInfo = new(packagePath);
        if (manifest.PackageSize > 0 && packageInfo.Length != manifest.PackageSize)
            throw new InvalidDataException("Downloaded patch ZIP size mismatch.");

        if (!string.IsNullOrWhiteSpace(manifest.PackageSha256))
        {
            string actualHash = await ComputeSha256Async(packagePath);
            if (!string.Equals(actualHash, manifest.PackageSha256.Trim(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Downloaded patch ZIP hash mismatch.");
        }

        ZipFile.ExtractToDirectory(packagePath, packageDir, overwriteFiles: true);

        string patchAssetDir = Path.Combine(packageDir, "patch-assets");
        if (!Directory.Exists(patchAssetDir))
            throw new InvalidDataException("Release package missing patch-assets folder.");

        Log("Release package extracted: " + packageDir);
        return patchAssetDir;
    }

    private static async Task<bool> IsFileCurrentAsync(string path, string sha256)
    {
        if (string.IsNullOrWhiteSpace(sha256) || !File.Exists(path))
            return false;

        string actualHash = await ComputeSha256Async(path);
        return string.Equals(actualHash, sha256.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string> ComputeSha256Async(string path)
    {
        await using FileStream stream = File.OpenRead(path);
        byte[] hash = await SHA256.HashDataAsync(stream);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string BuildPatchFileUrl(UpdateManifest manifest, UpdateFile file)
    {
        if (!string.IsNullOrWhiteSpace(file.Url))
            return file.Url.Trim() + "?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        if (string.IsNullOrWhiteSpace(manifest.PatchBaseUrl))
            throw new InvalidDataException("Patch file URL missing: " + file.Path);

        string assetName = string.IsNullOrWhiteSpace(file.AssetName)
            ? GetPatchAssetName(file.Path)
            : file.AssetName.Trim();

        return manifest.PatchBaseUrl.TrimEnd('/') + "/" + Uri.EscapeDataString(assetName) + "?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }

    private static string BuildPackageUrl(UpdateManifest manifest)
    {
        if (!string.IsNullOrWhiteSpace(manifest.PackageUrl))
            return manifest.PackageUrl.Trim();

        if (!string.IsNullOrWhiteSpace(manifest.PatchInstallerUrl))
            return "";

        if (string.IsNullOrWhiteSpace(manifest.PatchBaseUrl) || string.IsNullOrWhiteSpace(manifest.Version))
            return "";

        string version = manifest.Version.Trim().TrimStart('v', 'V');
        string packageName = $"LQAUTO-{version}-release.zip";
        return manifest.PatchBaseUrl.TrimEnd('/') + "/" + Uri.EscapeDataString(packageName);
    }

    private static string NormalizeRelativePath(string path)
    {
        string normalized = path.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar).Trim();
        if (string.IsNullOrWhiteSpace(normalized) || Path.IsPathRooted(normalized))
            throw new InvalidDataException("Invalid patch path: " + path);

        string[] parts = normalized.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        foreach (string part in parts)
        {
            if (part == "." || part == "..")
                throw new InvalidDataException("Invalid patch path: " + path);
        }

        return Path.Combine(parts);
    }

    private static string GetSafeChildPath(string root, string relativePath)
    {
        string rootFullPath = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string childFullPath = Path.GetFullPath(Path.Combine(rootFullPath, relativePath));

        if (!childFullPath.StartsWith(rootFullPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Patch path escapes target directory: " + relativePath);

        return childFullPath;
    }

    private static string GetPatchAssetName(string path)
    {
        string normalized = path.Replace('\\', '/').Trim('/');
        StringBuilder builder = new("patch-");

        foreach (char character in normalized)
        {
            builder.Append(char.IsLetterOrDigit(character) || character is '.' or '_' or '-'
                ? character
                : '-');
        }

        return builder.ToString();
    }

    private static void StartSilentInstallerAndRelaunch(string installerPath)
    {
        string currentExe = Environment.ProcessPath ?? Assembly.GetExecutingAssembly().Location;
        string currentDir = Path.GetDirectoryName(currentExe) ?? AppContext.BaseDirectory;
        string logFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LQAUTO",
            "setup-update.log");

        string command =
            "timeout /t 2 /nobreak >NUL && " +
            Quote(installerPath) + " /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS /LOG=" + Quote(logFile) + " /DIR=" + Quote(currentDir) +
            " && start \"\" " + Quote(currentExe);

        Log("CMD: " + command);

        ProcessStartInfo startInfo = new()
        {
            FileName = "cmd.exe",
            Arguments = "/C " + command,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = currentDir
        };

        Process.Start(startInfo);
    }

    private static void StartPatchApplyAndRelaunch(PatchUpdatePlan plan)
    {
        string scriptPath = Path.Combine(Path.GetDirectoryName(plan.StagingDir)!, "apply-patch.ps1");
        string logFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LQAUTO",
            "patch-update.log");

        string script =
            """
            param(
                [Parameter(Mandatory = $true)][string]$StagingDir,
                [Parameter(Mandatory = $true)][string]$TargetDir,
                [Parameter(Mandatory = $true)][string]$ExePath,
                [Parameter(Mandatory = $true)][int]$AppProcessId,
                [Parameter(Mandatory = $true)][string]$DeleteListPath,
                [Parameter(Mandatory = $true)][string]$LogFile
            )

            $ErrorActionPreference = 'Stop'
            Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase

            [xml]$xaml = @'
            <Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    Title="Cập nhật LQAUTO"
                    Width="520" Height="260"
                    WindowStartupLocation="CenterScreen"
                    ResizeMode="NoResize"
                    WindowStyle="None"
                    Topmost="True"
                    Background="#071011"
                    FontFamily="Segoe UI">
              <Border Margin="14" Padding="24" Background="#F2071011"
                      BorderBrush="#D9C66A18" BorderThickness="2">
                <Grid>
                  <Grid.RowDefinitions>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="Auto"/>
                    <RowDefinition Height="*"/>
                  </Grid.RowDefinitions>
                  <TextBlock Text="ĐANG ÁP DỤNG PATCH LQAUTO"
                             FontSize="22" FontWeight="Bold" Foreground="#FFE7A322"/>
                  <TextBlock Name="StatusText" Grid.Row="1" Margin="0,28,0,0"
                             Text="Đang chờ ứng dụng đóng..."
                             FontSize="16" FontWeight="SemiBold" Foreground="White"/>
                  <ProgressBar Name="ProgressBar" Grid.Row="2" Margin="0,18,0,0"
                               Height="16" Minimum="0" Maximum="100" Value="0"
                               Foreground="#FFE7A322" Background="#261A1F22"/>
                  <Grid Grid.Row="3" Margin="0,10,0,0">
                    <Grid.ColumnDefinitions>
                      <ColumnDefinition Width="*"/>
                      <ColumnDefinition Width="Auto"/>
                    </Grid.ColumnDefinitions>
                    <TextBlock Name="DetailText" Text="Vui lòng không tắt máy."
                               FontSize="12" Foreground="#AEECE6CF"
                               TextTrimming="CharacterEllipsis"/>
                    <TextBlock Name="PercentText" Grid.Column="1" Text="0%"
                               FontSize="12" FontWeight="Bold" Foreground="#FFFFD073"/>
                  </Grid>
                  <TextBlock Grid.Row="4" Margin="0,22,0,0"
                             Text="Ứng dụng sẽ tự mở lại sau khi patch hoàn tất."
                             FontSize="12" Foreground="#78FFFFFF"/>
                </Grid>
              </Border>
            </Window>
            '@

            $reader = [System.Xml.XmlNodeReader]::new($xaml)
            $window = [Windows.Markup.XamlReader]::Load($reader)
            $statusText = $window.FindName('StatusText')
            $detailText = $window.FindName('DetailText')
            $progressBar = $window.FindName('ProgressBar')
            $percentText = $window.FindName('PercentText')

            function Update-Ui {
                $window.Dispatcher.Invoke(
                    [Action]{},
                    [System.Windows.Threading.DispatcherPriority]::Background
                )
            }

            try {
                $logDirectory = Split-Path -Parent $LogFile
                New-Item -ItemType Directory -Force $logDirectory | Out-Null
                Add-Content -LiteralPath $LogFile -Encoding utf8 -Value "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] PATCH START"

                $window.Show()
                while (Get-Process -Id $AppProcessId -ErrorAction SilentlyContinue) {
                    Update-Ui
                    Start-Sleep -Milliseconds 100
                }

                $files = @(Get-ChildItem -LiteralPath $StagingDir -Recurse -File)
                $deletedFiles = if (Test-Path -LiteralPath $DeleteListPath) { @(Get-Content -LiteralPath $DeleteListPath | Where-Object { $_ -and $_.Trim() }) } else { @() }
                $total = $files.Count + $deletedFiles.Count
                $completed = 0
                $statusText.Text = 'Đang áp dụng bản cập nhật...'

                foreach ($relativePath in $deletedFiles) {
                    $candidate = [IO.Path]::GetFullPath((Join-Path $TargetDir $relativePath))
                    $targetRoot = [IO.Path]::GetFullPath($TargetDir).TrimEnd('\') + '\'
                    if (-not $candidate.StartsWith($targetRoot, [StringComparison]::OrdinalIgnoreCase)) {
                        throw "Đường dẫn xóa không hợp lệ: $relativePath"
                    }
                    if (Test-Path -LiteralPath $candidate -PathType Leaf) {
                        Remove-Item -LiteralPath $candidate -Force
                    }
                    elseif (Test-Path -LiteralPath $candidate -PathType Container) {
                        Remove-Item -LiteralPath $candidate -Recurse -Force
                    }

                    $completed++
                    $percent = if ($total -gt 0) { [Math]::Round($completed * 100.0 / $total) } else { 100 }
                    $progressBar.Value = $percent
                    $percentText.Text = "$percent%"
                    $detailText.Text = "$completed/$total  Xóa $relativePath"
                    Update-Ui
                }

                foreach ($file in $files) {
                    $relativePath = $file.FullName.Substring($StagingDir.TrimEnd('\').Length).TrimStart('\')
                    $destination = Join-Path $TargetDir $relativePath
                    $destinationDirectory = Split-Path -Parent $destination
                    New-Item -ItemType Directory -Force $destinationDirectory | Out-Null
                    Copy-Item -LiteralPath $file.FullName -Destination $destination -Force

                    $completed++
                    $percent = if ($total -gt 0) { [Math]::Round($completed * 100.0 / $total) } else { 100 }
                    $progressBar.Value = $percent
                    $percentText.Text = "$percent%"
                    $detailText.Text = "$completed/$total  $relativePath"
                    Update-Ui
                }

                $statusText.Text = 'Cập nhật hoàn tất'
                $detailText.Text = 'Đang mở lại LQAUTO...'
                $progressBar.Value = 100
                $percentText.Text = '100%'
                Update-Ui
                Add-Content -LiteralPath $LogFile -Encoding utf8 -Value "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] PATCH COMPLETE ($completed files)"
                Start-Sleep -Milliseconds 800
            }
            catch {
                $statusText.Text = 'Không thể áp dụng bản cập nhật'
                $detailText.Text = $_.Exception.Message
                $percentText.Text = ''
                Update-Ui
                Add-Content -LiteralPath $LogFile -Encoding utf8 -Value "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] PATCH FAILED: $($_.Exception)"
                Start-Sleep -Seconds 3
            }
            finally {
                Start-Process -FilePath $ExePath -WorkingDirectory $TargetDir
                $window.Close()
            }
            """;

        Directory.CreateDirectory(Path.GetDirectoryName(scriptPath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(logFile)!);
        File.WriteAllText(scriptPath, script, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        Log("PATCH SCRIPT: " + scriptPath);

        ProcessStartInfo startInfo = new()
        {
            FileName = "powershell.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            WorkingDirectory = plan.TargetDir
        };

        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-STA");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(scriptPath);
        startInfo.ArgumentList.Add("-StagingDir");
        startInfo.ArgumentList.Add(plan.StagingDir);
        startInfo.ArgumentList.Add("-TargetDir");
        startInfo.ArgumentList.Add(plan.TargetDir);
        startInfo.ArgumentList.Add("-ExePath");
        startInfo.ArgumentList.Add(plan.ExePath);
        startInfo.ArgumentList.Add("-AppProcessId");
        startInfo.ArgumentList.Add(Environment.ProcessId.ToString());
        startInfo.ArgumentList.Add("-DeleteListPath");
        startInfo.ArgumentList.Add(plan.DeleteListPath);
        startInfo.ArgumentList.Add("-LogFile");
        startInfo.ArgumentList.Add(logFile);

        Process.Start(startInfo);
    }

    private static void Report(
        IProgress<UpdateProgressInfo>? progress,
        string versionText,
        string status,
        string detail,
        double percent,
        bool isIndeterminate)
    {
        progress?.Report(new UpdateProgressInfo
        {
            VersionText = versionText,
            Status = status,
            Detail = detail,
            Percent = percent,
            IsIndeterminate = isIndeterminate
        });
    }

    private static string FormatBytes(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB" };
        double value = bytes;
        int unitIndex = 0;

        while (value >= 1024 && unitIndex < units.Length - 1)
        {
            value /= 1024;
            unitIndex++;
        }

        return unitIndex == 0
            ? $"{value:0} {units[unitIndex]}"
            : $"{value:0.0} {units[unitIndex]}";
    }

    private static string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";

    private static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}", Encoding.UTF8);
        }
        catch
        {
            // Ignore logging errors.
        }
    }

    private sealed class UpdateManifest
    {
        public string Version { get; set; } = "";
        public string InstallerUrl { get; set; } = "";
        public string PatchInstallerUrl { get; set; } = "";
        public string PatchInstallerSha256 { get; set; } = "";
        public long PatchInstallerSize { get; set; }
        public string PackageUrl { get; set; } = "";
        public string PackageSha256 { get; set; } = "";
        public long PackageSize { get; set; }
        public string PatchBaseUrl { get; set; } = "";
        public string Notes { get; set; } = "";
        public List<UpdateFile> Files { get; set; } = new();
        public List<string> DeletedFiles { get; set; } = new();
    }

    private sealed class UpdateFile
    {
        public string Path { get; set; } = "";
        public string Sha256 { get; set; } = "";
        public long Size { get; set; }
        public string AssetName { get; set; } = "";
        public string Url { get; set; } = "";
    }

    private sealed record PatchUpdatePlan(
        string StagingDir,
        string TargetDir,
        string ExePath,
        string DeleteListPath,
        int FileCount,
        long TotalBytes);
}
