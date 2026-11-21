using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using LQAUTO.FiveMServices;

namespace LQAUTO;

public partial class CaptureTargetView : UserControl
{
    private const string FiveMShortcutFileName = "fivem-shortcut.txt";
    private const string TemporaryFiveMShortcutPrefix = "LQAUTO-FiveM-";
    private const string TemporaryFiveMShortcutPattern = TemporaryFiveMShortcutPrefix + "*.lnk";
    private static readonly object TemporaryShortcutLock = new();
    private static readonly HashSet<string> TemporaryShortcutPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _statusTimer;
    private readonly DispatcherTimer _resourceTimer;
    private readonly DispatcherTimer _systemGifTimer;
    private bool _isSyncingTargetUi;
    private ulong _lastIdleTime;
    private ulong _lastKernelTime;
    private ulong _lastUserTime;
    private long _lastNetworkBytes;
    private DateTime _lastNetworkSampleUtc = DateTime.UtcNow;
    private DateTime _lastGpuQueryUtc = DateTime.MinValue;
    private DateTime _lastTempQueryUtc = DateTime.MinValue;
    private double _lastGpuUsage = -1;
    private double _lastGpuTemp = -1;
    private double _lastCpuTemp = -1;
    private bool _gpuQueryInFlight;
    private bool _cpuTempQueryInFlight;
    private readonly List<Bitmap> _systemGifFrames = new();
    private readonly List<int> _systemGifDelays = new();
    private int _systemGifFrameIndex;

    static CaptureTargetView()
    {
        AppDomain.CurrentDomain.ProcessExit += (_, _) => CleanupTemporaryFiveMShortcuts();
    }

    public CaptureTargetView()
    {
        InitializeComponent();

        CleanupTemporaryFiveMShortcuts();
        LoadTargetUi();
        LoadFiveMShortcut();
        LoadSystemGif();

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
        _statusTimer.Tick += (_, _) => UpdateTargetStatusText();

        _resourceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
        _resourceTimer.Tick += (_, _) => UpdateResourceStats();
        PrimeCpuCounter();
        PrimeNetworkCounter();
        UpdateResourceStats();

        _systemGifTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _systemGifTimer.Tick += (_, _) => AdvanceSystemGifFrame();

        AttachedToVisualTree += (_, _) => StartPreview();
        DetachedFromVisualTree += (_, _) => StopPreview();
    }

    public void StartPreview()
    {
        if (!_statusTimer.IsEnabled)
            _statusTimer.Start();

        if (!_resourceTimer.IsEnabled)
            _resourceTimer.Start();

        if (_systemGifFrames.Count > 1 && !_systemGifTimer.IsEnabled)
            _systemGifTimer.Start();
    }

    public void StopPreview()
    {
        _statusTimer.Stop();
        _resourceTimer.Stop();
        _systemGifTimer.Stop();
    }

    private void LoadSystemGif()
    {
        try
        {
            using Stream? stream = OpenSystemGifStream();
            if (stream is null)
                return;

            using System.Drawing.Image gif = System.Drawing.Image.FromStream(stream);
            FrameDimension dimension = new(gif.FrameDimensionsList[0]);
            int frameCount = Math.Max(1, gif.GetFrameCount(dimension));
            int[] delays = GetGifFrameDelays(gif, frameCount);

            for (int i = 0; i < frameCount; i++)
            {
                gif.SelectActiveFrame(dimension, i);
                using System.Drawing.Bitmap frame = new(gif.Width, gif.Height);
                using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(frame))
                    graphics.DrawImage(gif, 0, 0, gif.Width, gif.Height);

                using MemoryStream png = new();
                frame.Save(png, ImageFormat.Png);
                png.Position = 0;
                _systemGifFrames.Add(new Bitmap(png));
                _systemGifDelays.Add(delays[i]);
            }

            if (_systemGifFrames.Count > 0)
                SystemGifImage.Source = _systemGifFrames[0];
        }
        catch
        {
        }
    }

    private static Stream? OpenSystemGifStream()
    {
        string appDataPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "LQAUTO",
            "Media",
            "SYSTEM.gif");

        if (File.Exists(appDataPath))
            return File.OpenRead(appDataPath);

        string basePath = Path.Combine(AppContext.BaseDirectory, "Assets", "Videos", "SYSTEM.gif");
        if (File.Exists(basePath))
            return File.OpenRead(basePath);

        try
        {
            return AssetLoader.Open(new Uri("avares://LQAUTO/Assets/Videos/SYSTEM.gif"));
        }
        catch
        {
            return null;
        }
    }

    private static int[] GetGifFrameDelays(System.Drawing.Image gif, int frameCount)
    {
        int[] delays = Enumerable.Repeat(100, frameCount).ToArray();

        try
        {
            if (gif.GetPropertyItem(0x5100) is not { Value: { } value })
                return delays;

            for (int i = 0; i < frameCount && i * 4 + 3 < value.Length; i++)
            {
                int hundredths = BitConverter.ToInt32(value, i * 4);
                delays[i] = Math.Clamp(hundredths * 10, 33, 1000);
            }
        }
        catch
        {
        }

        return delays;
    }

    private void AdvanceSystemGifFrame()
    {
        if (_systemGifFrames.Count <= 1)
            return;

        _systemGifFrameIndex = (_systemGifFrameIndex + 1) % _systemGifFrames.Count;
        SystemGifImage.Source = _systemGifFrames[_systemGifFrameIndex];
        _systemGifTimer.Interval = TimeSpan.FromMilliseconds(_systemGifDelays[_systemGifFrameIndex]);
    }

    private void LoadTargetUi()
    {
        _isSyncingTargetUi = true;

        try
        {
            FiveMTargetSettings settings = FiveMTargetService.Settings;
            TargetModeBox.SelectedIndex = settings.Mode == FiveMTargetMode.ManualWindow ? 1 : 0;
            OnlyForegroundBox.IsChecked = settings.OnlyWhenForeground;
            UpdatePickButtonText(settings.Mode);
        }
        finally
        {
            _isSyncingTargetUi = false;
        }

        UpdateTargetStatusText();
    }

    private void SaveTargetUi()
    {
        if (_isSyncingTargetUi)
            return;

        FiveMTargetSettings settings = FiveMTargetService.Settings;
        FiveMTargetMode mode = TargetModeBox.SelectedIndex == 1
            ? FiveMTargetMode.ManualWindow
            : FiveMTargetMode.AutoFiveM;

        FiveMTargetSettings updated = new()
        {
            Mode = mode,
            OnlyWhenForeground = OnlyForegroundBox.IsChecked == true,
            ManualProcessId = settings.ManualProcessId,
            ManualProcessName = settings.ManualProcessName,
            ManualWindowTitle = settings.ManualWindowTitle
        };

        FiveMTargetService.UpdateSettings(updated);
        UpdatePickButtonText(updated.Mode);

        if (updated.Mode == FiveMTargetMode.AutoFiveM && FiveMAppCaptureService.HasPickedItem && !FiveMAppCaptureService.PickedItemLooksLikeFiveM)
            FiveMAppCaptureService.ClearPickedItem();

        FiveMAppCaptureService.Stop();
        UpdateTargetStatusText();
    }

    private void UpdatePickButtonText(FiveMTargetMode mode)
    {
        PickWindowButton.IsVisible = mode == FiveMTargetMode.ManualWindow;
        PickWindowButton.Content = "SELECT WINDOW";
    }

    private void UpdateTargetStatusText()
    {
        TargetStatusText.Text = FiveMTargetService.GetStatusText().ToUpperInvariant();
    }

    private void LoadFiveMShortcut()
    {
        try
        {
            string path = GetFiveMShortcutPath();
            if (File.Exists(path))
                FiveMShortcutBox.Text = File.ReadAllText(path).Trim();
        }
        catch
        {
        }
    }

    private void SaveFiveMShortcut()
    {
        try
        {
            Directory.CreateDirectory(GetSettingsFolderPath());
            File.WriteAllText(GetFiveMShortcutPath(), (FiveMShortcutBox.Text ?? string.Empty).Trim());
        }
        catch
        {
        }
    }

    private void OpenFiveM_Click(object? sender, RoutedEventArgs e)
    {
        SaveFiveMShortcut();
        CleanupTemporaryFiveMShortcuts();

        string shortcut = (FiveMShortcutBox.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(shortcut))
        {
            TargetStatusText.Text = "CHƯA NHẬP SHORTCUT FIVEM";
            return;
        }

        try
        {
            bool hasLaunchCommand = TryParseLaunchCommand(shortcut, out string fileName, out string arguments);

            if (File.Exists(shortcut.Trim().Trim('"')) &&
                string.Equals(Path.GetExtension(shortcut.Trim().Trim('"')), ".lnk", StringComparison.OrdinalIgnoreCase))
            {
                OpenTemporaryCopyOfShortcut(shortcut.Trim().Trim('"'));
            }
            else if (hasLaunchCommand && ContainsFiveMPureFlag(arguments))
            {
                string temporaryShortcutPath = OpenViaTemporaryShortcut(fileName, arguments);
                TargetStatusText.Text = "ĐÃ TẠO SHORTCUT TẠM: " + temporaryShortcutPath;
                return;
            }
            else if (TryExtractFiveMConnectUri(shortcut, out string connectUri))
            {
                OpenShellTarget(connectUri);
            }
            else if (hasLaunchCommand)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = true,
                    WorkingDirectory = File.Exists(fileName)
                        ? Path.GetDirectoryName(fileName) ?? AppContext.BaseDirectory
                        : AppContext.BaseDirectory
                });
            }
            else
            {
                OpenLikeShortcut(shortcut);
            }

            TargetStatusText.Text = "ĐÃ MỞ FIVEM";
        }
        catch (Exception ex)
        {
            try
            {
                OpenLikeShortcut(shortcut);
                TargetStatusText.Text = "ĐÃ MỞ FIVEM";
            }
            catch
            {
                TargetStatusText.Text = ("LỖI MỞ FIVEM: " + ex.Message).ToUpperInvariant();
            }
        }
    }

    private void FiveMShortcutBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        SaveFiveMShortcut();
    }

    private static bool IsUriLike(string value)
    {
        return Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) &&
               uri.Scheme.Length > 1 &&
               !string.IsNullOrWhiteSpace(uri.Scheme);
    }

    private static void OpenLikeShortcut(string command)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/d /c start \"\" " + command,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = AppContext.BaseDirectory
        });
    }

    private static void OpenShellTarget(string target)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = target,
            UseShellExecute = true,
            WorkingDirectory = AppContext.BaseDirectory
        });
    }

    private static bool ContainsFiveMPureFlag(string arguments)
    {
        return SplitCommandLine(arguments)
            .Any(token => token.StartsWith("-pure_", StringComparison.OrdinalIgnoreCase));
    }

    private static string OpenViaTemporaryShortcut(string fileName, string arguments)
    {
        if (!File.Exists(fileName))
            throw new FileNotFoundException("Không tìm thấy FiveM.exe", fileName);

        string shortcutFolder = GetTemporaryShortcutFolderPath();
        Directory.CreateDirectory(shortcutFolder);
        string shortcutPath = Path.Combine(shortcutFolder, $"{TemporaryFiveMShortcutPrefix}{DateTime.UtcNow:yyyyMMddHHmmssfff}.lnk");
        string workingDirectory = Path.GetDirectoryName(fileName) ?? AppContext.BaseDirectory;

        Type? shellType = Type.GetTypeFromProgID("WScript.Shell");
        if (shellType == null)
            throw new InvalidOperationException("Windows Script Host không khả dụng để tạo shortcut.");

        object? shell = null;
        object? shortcut = null;

        try
        {
            shell = Activator.CreateInstance(shellType);
            if (shell == null)
                throw new InvalidOperationException("Không tạo được WScript.Shell.");

            shortcut = shellType.InvokeMember(
                "CreateShortcut",
                System.Reflection.BindingFlags.InvokeMethod,
                null,
                shell,
                new object[] { shortcutPath });

            if (shortcut == null)
                throw new InvalidOperationException("Không tạo được shortcut FiveM.");

            Type shortcutType = shortcut.GetType();
            shortcutType.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { fileName });
            shortcutType.InvokeMember("Arguments", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
            shortcutType.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { workingDirectory });
            shortcutType.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { fileName + ",0" });
            shortcutType.InvokeMember("WindowStyle", System.Reflection.BindingFlags.SetProperty, null, shortcut, new object[] { 1 });
            shortcutType.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, shortcut, Array.Empty<object>());
        }
        finally
        {
            if (shortcut != null && Marshal.IsComObject(shortcut))
                Marshal.FinalReleaseComObject(shortcut);

            if (shell != null && Marshal.IsComObject(shell))
                Marshal.FinalReleaseComObject(shell);
        }

        TrackTemporaryShortcut(shortcutPath);
        OpenShortcutLikeDesktop(shortcutPath);
        ScheduleDeleteTemporaryShortcut(shortcutPath);
        return shortcutPath;
    }

    private static string GetTemporaryShortcutFolderPath()
    {
        string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return !string.IsNullOrWhiteSpace(desktopPath) && Directory.Exists(desktopPath)
            ? desktopPath
            : GetSettingsFolderPath();
    }

    private static void ScheduleDeleteTemporaryShortcut(string shortcutPath)
    {
        TrackTemporaryShortcut(shortcutPath);

        _ = System.Threading.Tasks.Task.Run(async () =>
        {
            await System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(20));

            for (int attempt = 0; attempt < 60; attempt++)
            {
                if (TryDeleteTemporaryShortcut(shortcutPath))
                    return;

                await System.Threading.Tasks.Task.Delay(TimeSpan.FromSeconds(5));
            }
        });
    }

    private static void OpenTemporaryCopyOfShortcut(string sourceShortcutPath)
    {
        if (!File.Exists(sourceShortcutPath))
            throw new FileNotFoundException("Không tìm thấy shortcut FiveM", sourceShortcutPath);

        string desktopPath = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(desktopPath) || !Directory.Exists(desktopPath))
            desktopPath = GetSettingsFolderPath();

        Directory.CreateDirectory(desktopPath);

        string tempName = TemporaryFiveMShortcutPrefix + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture) + ".lnk";
        string tempShortcutPath = Path.Combine(desktopPath, tempName);

        File.Copy(sourceShortcutPath, tempShortcutPath, overwrite: true);
        TrackTemporaryShortcut(tempShortcutPath);
        OpenShortcutLikeDesktop(tempShortcutPath);
        ScheduleDeleteTemporaryShortcut(tempShortcutPath);
    }

    private static void TrackTemporaryShortcut(string shortcutPath)
    {
        if (string.IsNullOrWhiteSpace(shortcutPath))
            return;

        lock (TemporaryShortcutLock)
            TemporaryShortcutPaths.Add(Path.GetFullPath(shortcutPath));
    }

    private static bool TryDeleteTemporaryShortcut(string shortcutPath)
    {
        try
        {
            if (File.Exists(shortcutPath))
                File.Delete(shortcutPath);

            lock (TemporaryShortcutLock)
                TemporaryShortcutPaths.Remove(Path.GetFullPath(shortcutPath));

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void CleanupTemporaryFiveMShortcuts()
    {
        List<string> paths = new();

        lock (TemporaryShortcutLock)
            paths.AddRange(TemporaryShortcutPaths);

        AddTemporaryShortcutFiles(paths, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        AddTemporaryShortcutFiles(paths, GetSettingsFolderPath());

        foreach (string path in paths.Distinct(StringComparer.OrdinalIgnoreCase))
            TryDeleteTemporaryShortcut(path);
    }

    private static void AddTemporaryShortcutFiles(List<string> paths, string folder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                return;

            paths.AddRange(Directory.EnumerateFiles(folder, TemporaryFiveMShortcutPattern, SearchOption.TopDirectoryOnly));
        }
        catch
        {
        }
    }

    private static void OpenShortcutLikeDesktop(string shortcutPath)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = QuoteCommandArgument(shortcutPath),
            UseShellExecute = true,
            WorkingDirectory = Path.GetDirectoryName(shortcutPath) ?? AppContext.BaseDirectory
        });
    }

    private static string QuoteCommandArgument(string value)
    {
        return "\"" + value.Replace("\"", "\\\"") + "\"";
    }

    private static bool TryParseLaunchCommand(string command, out string fileName, out string arguments)
    {
        fileName = string.Empty;
        arguments = string.Empty;

        command = command.Trim();
        if (string.IsNullOrWhiteSpace(command))
            return false;

        if (File.Exists(command) || Directory.Exists(command))
        {
            fileName = command.Trim('"');
            return true;
        }

        string? parsedFile = null;
        string parsedArguments = string.Empty;

        if (command.StartsWith('"'))
        {
            int closeQuote = command.IndexOf('"', 1);
            if (closeQuote > 1)
            {
                parsedFile = command[1..closeQuote];
                parsedArguments = command[(closeQuote + 1)..].Trim();
            }
        }
        else
        {
            foreach (string extension in new[] { ".exe", ".lnk", ".bat", ".cmd" })
            {
                int index = command.IndexOf(extension, StringComparison.OrdinalIgnoreCase);
                if (index < 0)
                    continue;

                int end = index + extension.Length;
                parsedFile = command[..end].Trim().Trim('"');
                parsedArguments = command[end..].Trim();
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(parsedFile) || !File.Exists(parsedFile))
        {
            if (IsUriLike(command))
            {
                fileName = command;
                return true;
            }

            return false;
        }

        fileName = parsedFile;
        arguments = parsedArguments;
        return true;
    }

    private static bool TryExtractFiveMConnectUri(string command, out string uri)
    {
        uri = string.Empty;

        string[] tokens = SplitCommandLine(command);
        for (int i = 0; i < tokens.Length; i++)
        {
            string token = tokens[i];
            if (!string.Equals(token, "+connect", StringComparison.OrdinalIgnoreCase))
                continue;

            if (i + 1 >= tokens.Length)
                return false;

            string address = tokens[i + 1].Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(address))
                return false;

            uri = "fivem://connect/" + address;
            return true;
        }

        return false;
    }

    private static string[] SplitCommandLine(string command)
    {
        List<string> tokens = new();
        bool inQuotes = false;
        int start = -1;

        for (int i = 0; i < command.Length; i++)
        {
            char c = command[i];
            if (c == '"')
            {
                if (start < 0)
                    start = i;

                inQuotes = !inQuotes;
                continue;
            }

            if (!char.IsWhiteSpace(c) || inQuotes)
            {
                if (start < 0)
                    start = i;

                continue;
            }

            if (start >= 0)
            {
                tokens.Add(command[start..i].Trim().Trim('"'));
                start = -1;
            }
        }

        if (start >= 0)
            tokens.Add(command[start..].Trim().Trim('"'));

        return tokens.Where(token => !string.IsNullOrWhiteSpace(token)).ToArray();
    }

    private static string GetFiveMShortcutPath()
    {
        return Path.Combine(GetSettingsFolderPath(), FiveMShortcutFileName);
    }

    private static string GetSettingsFolderPath()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "LQAUTO");
    }

    private async void PickCaptureItem_Click(object? sender, RoutedEventArgs e)
    {
        if (FiveMTargetService.Settings.Mode != FiveMTargetMode.ManualWindow)
            return;

        await OpenPickerAsync();
    }

    private async System.Threading.Tasks.Task OpenPickerAsync()
    {
        try
        {
            nint ownerHwnd = TopLevel.GetTopLevel(this)?.TryGetPlatformHandle()?.Handle ?? 0;
            bool ok = await FiveMAppCaptureService.PickCaptureItemAsync(ownerHwnd);

            if (!ok)
            {
                TargetStatusText.Text = "MANUAL WINDOW NOT SELECTED";
                return;
            }

            UpdateTargetStatusText();
        }
        catch (Exception ex)
        {
            TargetStatusText.Text = ("PICKER ERROR: " + ex.Message).ToUpperInvariant();
        }
    }

    private async void TargetModeBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        SaveTargetUi();

        if (!_isSyncingTargetUi && TargetModeBox.SelectedIndex == 1)
            await OpenPickerAsync();
    }

    private void OnlyForegroundBox_IsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        SaveTargetUi();
    }

    private void PrimeCpuCounter()
    {
        if (GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user))
        {
            _lastIdleTime = ToUInt64(idle);
            _lastKernelTime = ToUInt64(kernel);
            _lastUserTime = ToUInt64(user);
        }
    }

    private void PrimeNetworkCounter()
    {
        _lastNetworkBytes = GetNetworkBytes();
        _lastNetworkSampleUtc = DateTime.UtcNow;
    }

    private void UpdateResourceStats()
    {
        try
        {
            double cpu = GetCpuUsagePercent();
            CpuValueText.Text = cpu >= 0 ? $"{cpu:0}%" : "N/A";
            SetHudMeter(CpuTrack, CpuFill, cpu, cpu >= 0);

            StartGpuQueryIfNeeded();

            GpuValueText.Text = _lastGpuUsage >= 0 ? $"{_lastGpuUsage:0}%" : "N/A";
            SetHudMeter(GpuTrack, GpuFill, _lastGpuUsage, _lastGpuUsage >= 0);

            StartCpuTempQueryIfNeeded();

            CpuTempValueText.Text = _lastCpuTemp >= 0 ? $"{_lastCpuTemp:0}°C" : "N/A";
            GpuTempValueText.Text = _lastGpuTemp >= 0 ? $"{_lastGpuTemp:0}°C" : "N/A";
            SetHudMeter(CpuTempTrack, CpuTempFill, _lastCpuTemp, _lastCpuTemp >= 0, 100);
            SetHudMeter(GpuTempTrack, GpuTempFill, _lastGpuTemp, _lastGpuTemp >= 0, 100);

            if (TryGetMemory(out double usedPercent, out ulong usedMb, out ulong totalMb))
            {
                RamValueText.Text = $"{usedPercent:0}%  {usedMb:N0}/{totalMb:N0} MB";
                SetHudMeter(RamTrack, RamFill, usedPercent, true);
            }
            else
            {
                RamValueText.Text = "N/A";
                SetHudMeter(RamTrack, RamFill, 0, false);
            }

            double networkKbps = GetNetworkKbps();
            InternetValueText.Text = networkKbps >= 1024
                ? $"{networkKbps / 1024d:0.0} MB/S"
                : $"{networkKbps:0} KB/S";
            SetHudMeter(InternetTrack, InternetFill, Math.Min(networkKbps / 1024d * 8d, 100d), true);
        }
        catch
        {
            CpuValueText.Text = "N/A";
            GpuValueText.Text = "N/A";
            CpuTempValueText.Text = "N/A";
            GpuTempValueText.Text = "N/A";
            RamValueText.Text = "N/A";
            InternetValueText.Text = "N/A";
            SetHudMeter(CpuTrack, CpuFill, 0, false);
            SetHudMeter(GpuTrack, GpuFill, 0, false);
            SetHudMeter(CpuTempTrack, CpuTempFill, 0, false);
            SetHudMeter(GpuTempTrack, GpuTempFill, 0, false);
            SetHudMeter(RamTrack, RamFill, 0, false);
            SetHudMeter(InternetTrack, InternetFill, 0, false);
        }
    }

    private void StartGpuQueryIfNeeded()
    {
        if (_gpuQueryInFlight || (DateTime.UtcNow - _lastGpuQueryUtc).TotalSeconds < 8)
            return;

        _gpuQueryInFlight = true;
        _lastGpuQueryUtc = DateTime.UtcNow;

        _ = System.Threading.Tasks.Task.Run(QueryNvidiaGpu).ContinueWith(task =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion)
                        (_lastGpuUsage, _lastGpuTemp) = task.Result;
                }
                finally
                {
                    _gpuQueryInFlight = false;
                }
            });
        });
    }

    private void StartCpuTempQueryIfNeeded()
    {
        if (_cpuTempQueryInFlight || (DateTime.UtcNow - _lastTempQueryUtc).TotalSeconds < 20)
            return;

        _cpuTempQueryInFlight = true;
        _lastTempQueryUtc = DateTime.UtcNow;

        _ = System.Threading.Tasks.Task.Run(QueryCpuThermalZone).ContinueWith(task =>
        {
            Dispatcher.UIThread.Post(() =>
            {
                try
                {
                    if (task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion)
                        _lastCpuTemp = task.Result;
                }
                finally
                {
                    _cpuTempQueryInFlight = false;
                }
            });
        });
    }

    private static void SetHudMeter(Border track, Border fill, double value, bool valid, double maximum = 100)
    {
        double width = Math.Max(0, track.Bounds.Width - 2);
        if (width <= 0)
            width = 360;

        double percent = valid ? Math.Clamp(value / maximum, 0, 1) : 0;
        fill.Width = width * percent;
        fill.Opacity = valid ? 0.92 : 0.18;
    }

    private double GetCpuUsagePercent()
    {
        if (!GetSystemTimes(out FILETIME idle, out FILETIME kernel, out FILETIME user))
            return -1;

        ulong idleTime = ToUInt64(idle);
        ulong kernelTime = ToUInt64(kernel);
        ulong userTime = ToUInt64(user);

        ulong idleDiff = idleTime - _lastIdleTime;
        ulong kernelDiff = kernelTime - _lastKernelTime;
        ulong userDiff = userTime - _lastUserTime;
        ulong totalDiff = kernelDiff + userDiff;

        _lastIdleTime = idleTime;
        _lastKernelTime = kernelTime;
        _lastUserTime = userTime;

        if (totalDiff == 0)
            return 0;

        return Math.Clamp((totalDiff - idleDiff) * 100.0 / totalDiff, 0, 100);
    }

    private static bool TryGetMemory(out double usedPercent, out ulong usedMb, out ulong totalMb)
    {
        MEMORYSTATUSEX memory = new();
        memory.dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>();

        if (!GlobalMemoryStatusEx(ref memory))
        {
            usedPercent = 0;
            usedMb = 0;
            totalMb = 0;
            return false;
        }

        ulong used = memory.ullTotalPhys - memory.ullAvailPhys;
        totalMb = memory.ullTotalPhys / 1024 / 1024;
        usedMb = used / 1024 / 1024;
        usedPercent = memory.ullTotalPhys == 0 ? 0 : used * 100.0 / memory.ullTotalPhys;
        return true;
    }

    private double GetNetworkKbps()
    {
        long currentBytes = GetNetworkBytes();
        DateTime now = DateTime.UtcNow;
        double seconds = Math.Max(0.001, (now - _lastNetworkSampleUtc).TotalSeconds);
        long diff = Math.Max(0, currentBytes - _lastNetworkBytes);

        _lastNetworkBytes = currentBytes;
        _lastNetworkSampleUtc = now;

        return diff / 1024d / seconds;
    }

    private static long GetNetworkBytes()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(nic => nic.OperationalStatus == OperationalStatus.Up && nic.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .Select(nic => nic.GetIPv4Statistics())
                .Sum(stat => Math.Max(0L, stat.BytesReceived) + Math.Max(0L, stat.BytesSent));
        }
        catch
        {
            return 0;
        }
    }

    private static (double Usage, double Temperature) QueryNvidiaGpu()
    {
        string output = RunHiddenProcess("nvidia-smi", "--query-gpu=utilization.gpu,temperature.gpu --format=csv,noheader,nounits", 1200);
        if (string.IsNullOrWhiteSpace(output))
            return (-1, -1);

        string firstLine = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty;
        string[] parts = firstLine.Split(',');
        if (parts.Length < 2)
            return (-1, -1);

        double usage = ParseInvariant(parts[0]);
        double temp = ParseInvariant(parts[1]);
        return (usage, temp);
    }

    private static double QueryCpuThermalZone()
    {
        string output = RunHiddenProcess("powershell", "-NoProfile -ExecutionPolicy Bypass -Command \"try { $t = Get-CimInstance -Namespace root/wmi -ClassName MSAcpi_ThermalZoneTemperature -ErrorAction Stop | Select-Object -First 1 -ExpandProperty CurrentTemperature; if ($t) { [math]::Round(($t / 10) - 273.15, 0) } } catch { }\"", 1600);
        return ParseInvariant(output);
    }

    private static string RunHiddenProcess(string fileName, string arguments, int timeoutMs)
    {
        try
        {
            using Process process = new()
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                }
            };

            process.Start();
            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(); } catch { }
                return string.Empty;
            }

            return process.StandardOutput.ReadToEnd().Trim();
        }
        catch
        {
            return string.Empty;
        }
    }

    private static double ParseInvariant(string value)
    {
        string cleaned = new(value.Where(c => char.IsDigit(c) || c == '.' || c == ',' || c == '-').ToArray());
        cleaned = cleaned.Replace(',', '.').Trim();
        return double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out double result) ? result : -1;
    }

    private static ulong ToUInt64(FILETIME time)
    {
        return ((ulong)time.dwHighDateTime << 32) | time.dwLowDateTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }
}
