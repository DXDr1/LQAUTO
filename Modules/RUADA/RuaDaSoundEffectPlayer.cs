using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace LQAUTO.Modules.RuaDa;

public static class RuaDaSoundEffectPlayer
{
    public const string NoneItem = "Không phát âm thanh";

    public static string LastStatus { get; private set; } = "Audio chưa chạy";

    public static IReadOnlyList<string> LoadSoundNames()
    {
        RuaDaAssetPaths.EnsureFolders();
        List<string> items = new() { NoneItem };

        foreach (string file in Directory.EnumerateFiles(RuaDaAssetPaths.SoundFolder, "*.*", SearchOption.TopDirectoryOnly)
            .Where(IsAudioFile)
            .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            items.Add(Path.GetFileName(file));
        }

        return items;
    }

    public static void Play(string? soundName)
    {
        if (string.IsNullOrWhiteSpace(soundName) || string.Equals(soundName, NoneItem, StringComparison.OrdinalIgnoreCase))
        {
            LastStatus = "Đã tắt âm cảnh báo";
            return;
        }

        string path = Path.Combine(RuaDaAssetPaths.SoundFolder, soundName);
        if (!File.Exists(path) || !IsAudioFile(path))
        {
            LastStatus = $"Không tìm thấy audio: {soundName}";
            return;
        }

        LastStatus = $"Đang phát audio: {Path.GetFileName(path)}";
        _ = Task.Run(() =>
        {
            try
            {
                using AudioFileReader reader = new(path) { Volume = 1.0f };
                using WaveOutEvent output = new() { DesiredLatency = 80 };
                using ManualResetEventSlim playbackCompleted = new(false);
                Exception? playbackError = null;

                output.PlaybackStopped += (_, args) =>
                {
                    playbackError = args.Exception;
                    playbackCompleted.Set();
                };

                output.Init(reader);
                output.Play();

                // Playback starts asynchronously. Waiting for PlaybackStopped keeps the
                // output and reader alive until the warning sound has actually finished.
                playbackCompleted.Wait();

                LastStatus = playbackError == null
                    ? $"Đã phát audio: {Path.GetFileName(path)}"
                    : $"Audio lỗi: {playbackError.Message}";
            }
            catch (Exception ex)
            {
                LastStatus = $"Audio lỗi: {ex.Message}";
            }
        });
    }

    private static bool IsAudioFile(string file)
    {
        string ext = Path.GetExtension(file).ToLowerInvariant();
        return ext is ".wav" or ".mp3" or ".aiff" or ".wma";
    }
}
