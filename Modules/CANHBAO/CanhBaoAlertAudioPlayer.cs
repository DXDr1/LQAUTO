using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace LQAUTO.Modules.CanhBao;

public sealed class CanhBaoAudioOutputDevice
{
    public CanhBaoAudioOutputDevice(string id, string name, bool isDefault)
    {
        Id = id;
        Name = name;
        IsDefault = isDefault;
    }

    public string Id { get; }

    public string Name { get; }

    public bool IsDefault { get; }

    public override string ToString()
    {
        return IsDefault ? $"Mặc định - {Name}" : Name;
    }
}

public static class CanhBaoAlertAudioPlayer
{
    private static readonly object PlayLock = new();
    private static readonly object TokenLock = new();
    private static readonly object OutputLock = new();
    private static readonly Dictionary<string, CancellationTokenSource> PlaybackTokens = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, IWavePlayer> ActiveOutputs = new(StringComparer.OrdinalIgnoreCase);

    public static string LastStatus { get; private set; } = "Audio chưa chạy";

    public static IReadOnlyList<CanhBaoAudioOutputDevice> GetOutputDevices()
    {
        List<CanhBaoAudioOutputDevice> devices = new();

        try
        {
            using MMDeviceEnumerator enumerator = new();
            string defaultId = string.Empty;
            string defaultName = "Default Windows Output";

            try
            {
                MMDevice defaultDevice = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                defaultId = defaultDevice.ID;
                defaultName = defaultDevice.FriendlyName;
            }
            catch
            {
            }

            devices.Add(new CanhBaoAudioOutputDevice(string.Empty, defaultName, true));

            foreach (MMDevice device in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                if (string.Equals(device.ID, defaultId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                devices.Add(new CanhBaoAudioOutputDevice(device.ID, device.FriendlyName, false));
            }
        }
        catch
        {
            devices.Clear();
            devices.Add(new CanhBaoAudioOutputDevice(string.Empty, "Default Windows Output", true));
        }

        return devices;
    }

    public static void Play(string fileName, int volume, string? outputDeviceId, int repeatCount)
    {
        string? filePath = FindAudioFile(fileName);

        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            LastStatus = $"Không tìm thấy audio: {fileName}";
            return;
        }

        CancellationTokenSource cancellation = ReplaceCancellation(fileName);
        int normalizedVolume = NormalizeVolume(volume);
        int normalizedRepeatCount = NormalizeRepeatCount(repeatCount);
        string outputName = GetOutputDeviceName(outputDeviceId);
        LastStatus = $"Đang phát WAV: {Path.GetFileName(filePath)} | Volume {normalizedVolume}% | {outputName}";
        _ = Task.Run(() => PlayInternal(fileName, filePath, normalizedRepeatCount, normalizedVolume, outputDeviceId, cancellation.Token));
    }

    public static void Stop(string fileName)
    {
        CancelPlayback(fileName);
        StopOutput(fileName);
    }

    public static void StopAll()
    {
        lock (TokenLock)
        {
            foreach (CancellationTokenSource cancellation in PlaybackTokens.Values)
            {
                cancellation.Cancel();
            }

            PlaybackTokens.Clear();
        }

        StopAllOutputs();
        LastStatus = "Đã dừng audio";
    }

    public static string TestPlay(string fileName, int volume, string? outputDeviceId, int repeatCount = 1)
    {
        string? filePath = FindAudioFile(fileName);

        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            LastStatus = $"Không tìm thấy audio: {fileName}";
            return LastStatus;
        }

        int normalizedVolume = NormalizeVolume(volume);
        int normalizedRepeatCount = NormalizeRepeatCount(repeatCount);
        string outputName = GetOutputDeviceName(outputDeviceId);
        LastStatus = $"Test WAV: {Path.GetFileName(filePath)} x{normalizedRepeatCount} | Volume {normalizedVolume}% | {outputName}";
        _ = Task.Run(() => PlayInternal(fileName, filePath, normalizedRepeatCount, normalizedVolume, outputDeviceId, CancellationToken.None));

        return LastStatus;
    }

    private static void PlayInternal(string fileName, string filePath, int repeatCount, int volume, string? outputDeviceId, CancellationToken cancellationToken)
    {
        lock (PlayLock)
        {
            try
            {
                for (int i = 0; i < repeatCount; i++)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        LastStatus = $"Đã dừng WAV: {Path.GetFileName(filePath)}";
                        return;
                    }

                    using AudioFileReader reader = new(filePath)
                    {
                        Volume = volume / 100f
                    };

                    using IWavePlayer output = CreateWasapiOutput(outputDeviceId);
                    RegisterOutput(fileName, output);

                    output.Init(reader);
                    output.Play();

                    while (output.PlaybackState == PlaybackState.Playing)
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            output.Stop();
                            LastStatus = $"Đã dừng WAV: {Path.GetFileName(filePath)}";
                            return;
                        }

                        Thread.Sleep(20);
                    }

                    UnregisterOutput(fileName, output);
                }

                LastStatus = $"Đã phát WAV: {Path.GetFileName(filePath)} | Volume {volume}%";
            }
            catch (Exception ex)
            {
                LastStatus = $"Audio lỗi: {ex.Message}";
            }
            finally
            {
                StopOutput(fileName);
                RemoveCancellation(fileName);
            }
        }
    }

    private static IWavePlayer CreateWasapiOutput(string? outputDeviceId)
    {
        MMDevice? device = ResolveDevice(outputDeviceId);

        return device == null
            ? new WasapiOut(AudioClientShareMode.Shared, 50)
            : new WasapiOut(device, AudioClientShareMode.Shared, true, 50);
    }

    private static MMDevice? ResolveDevice(string? outputDeviceId)
    {
        if (string.IsNullOrWhiteSpace(outputDeviceId))
        {
            return null;
        }

        try
        {
            using MMDeviceEnumerator enumerator = new();
            return enumerator.GetDevice(outputDeviceId);
        }
        catch
        {
            return null;
        }
    }

    private static string GetOutputDeviceName(string? outputDeviceId)
    {
        if (string.IsNullOrWhiteSpace(outputDeviceId))
        {
            return "Session riêng / Default Output";
        }

        try
        {
            using MMDeviceEnumerator enumerator = new();
            return enumerator.GetDevice(outputDeviceId).FriendlyName;
        }
        catch
        {
            return "Session riêng / Default Output";
        }
    }

    private static void RegisterOutput(string fileName, IWavePlayer output)
    {
        lock (OutputLock)
        {
            if (ActiveOutputs.TryGetValue(fileName, out IWavePlayer? previous))
            {
                try
                {
                    previous.Stop();
                }
                catch
                {
                }
            }

            ActiveOutputs[fileName] = output;
        }
    }

    private static void UnregisterOutput(string fileName, IWavePlayer output)
    {
        lock (OutputLock)
        {
            if (ActiveOutputs.TryGetValue(fileName, out IWavePlayer? current) && ReferenceEquals(current, output))
            {
                ActiveOutputs.Remove(fileName);
            }
        }
    }

    private static void StopOutput(string fileName)
    {
        lock (OutputLock)
        {
            if (!ActiveOutputs.TryGetValue(fileName, out IWavePlayer? output))
            {
                return;
            }

            try
            {
                output.Stop();
            }
            catch
            {
            }

            ActiveOutputs.Remove(fileName);
        }
    }

    private static void StopAllOutputs()
    {
        lock (OutputLock)
        {
            foreach (IWavePlayer output in ActiveOutputs.Values)
            {
                try
                {
                    output.Stop();
                }
                catch
                {
                }
            }

            ActiveOutputs.Clear();
        }
    }

    private static CancellationTokenSource ReplaceCancellation(string fileName)
    {
        lock (TokenLock)
        {
            if (PlaybackTokens.TryGetValue(fileName, out CancellationTokenSource? previous))
            {
                previous.Cancel();
                PlaybackTokens.Remove(fileName);
            }

            CancellationTokenSource cancellation = new();
            PlaybackTokens[fileName] = cancellation;
            return cancellation;
        }
    }

    private static void CancelPlayback(string fileName)
    {
        lock (TokenLock)
        {
            if (!PlaybackTokens.TryGetValue(fileName, out CancellationTokenSource? cancellation))
            {
                return;
            }

            cancellation.Cancel();
            PlaybackTokens.Remove(fileName);
        }
    }

    private static void RemoveCancellation(string fileName)
    {
        lock (TokenLock)
        {
            if (!PlaybackTokens.TryGetValue(fileName, out CancellationTokenSource? cancellation))
            {
                return;
            }

            cancellation.Dispose();
            PlaybackTokens.Remove(fileName);
        }
    }

    private static int NormalizeVolume(int volume)
    {
        return Math.Clamp(volume, 0, 100);
    }

    private static int NormalizeRepeatCount(int repeatCount)
    {
        return Math.Clamp(repeatCount, 1, 5);
    }

    private static string? FindAudioFile(string fileName)
    {
        string normalizedFileName = Path.ChangeExtension(fileName, ".wav");

        string[] baseFolders =
        [
            AppContext.BaseDirectory,
            Directory.GetCurrentDirectory()
        ];

        foreach (string baseFolder in baseFolders)
        {
            string? current = baseFolder;

            for (int i = 0; i < 10 && !string.IsNullOrWhiteSpace(current); i++)
            {
                string candidate = Path.Combine(current, "Modules", "CANHBAO", "TEMPLATES", normalizedFileName);

                if (File.Exists(candidate))
                {
                    return candidate;
                }

                current = Directory.GetParent(current)?.FullName;
            }
        }

        return null;
    }
}
