using System;
using System.Collections.Generic;
using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace LQAUTO.Core;

public static class UiButtonClickSoundPlayer
{
    private static readonly object Gate = new();
    private static readonly WaveFormat OutputFormat = WaveFormat.CreateIeeeFloatWaveFormat(44100, 2);
    private static readonly Dictionary<string, CachedSound> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, float> FileGain = new(StringComparer.OrdinalIgnoreCase)
    {
        ["button_click.wav"] = 0.70f,
        ["button_on.wav"] = 0.78f,
        ["button_off.wav"] = 0.36f,
        ["switch_on.wav"] = 1.75f,
        ["switch_off.wav"] = 1.05f
    };

    private static float _appVolume = 0.34f;
    private const float KeepAliveAmplitude = 0.00012f;
    private static MixingSampleProvider? _mixer;
    private static WaveOutEvent? _output;
    private static DateTime _lastPlayedAt = DateTime.MinValue;

    public static void Play()
        => PlayFile("button_click.wav");

    public static void SetAppVolume(double volume)
    {
        lock (Gate)
            _appVolume = (float)Math.Clamp(volume, 0.0, 1.0);
    }

    public static void PlayOn()
        => PlayButtonOn();

    public static void PlayOff()
        => PlayButtonOff();

    public static void PlayButtonToggle(bool enabled)
    {
        if (enabled)
            PlayButtonOn();
        else
            PlayButtonOff();
    }

    public static void PlayButtonOn()
        => PlayFile("button_on.wav");

    public static void PlayButtonOff()
        => PlayFile("button_off.wav");

    public static void PlayToggle(bool enabled)
        => PlaySwitch(enabled);

    public static void PlaySwitch(bool enabled)
    {
        if (enabled)
            PlaySwitchOn();
        else
            PlaySwitchOff();
    }

    public static void PlaySwitchOn()
        => PlayFile("switch_on.wav");

    public static void PlaySwitchOff()
        => PlayFile("switch_off.wav");

    private static void PlayFile(string fileName)
    {
        try
        {
            lock (Gate)
            {
                DateTime now = DateTime.UtcNow;
                if ((now - _lastPlayedAt).TotalMilliseconds < 18)
                    return;

                _lastPlayedAt = now;

                EnsureOutputLocked();

                CachedSound sound = GetSoundLocked(fileName);
                float gain = FileGain.TryGetValue(fileName, out float fileGain) ? fileGain : 1f;
                float volume = Math.Clamp(_appVolume * gain, 0.0f, 0.95f);
                if (volume <= 0f)
                    return;

                _mixer?.AddMixerInput(new VolumeSampleProvider(new CachedSoundSampleProvider(sound))
                {
                    Volume = volume
                });
            }
        }
        catch
        {
        }
    }

    private static void EnsureOutputLocked()
    {
        if (_mixer != null && _output != null)
        {
            if (_output.PlaybackState != PlaybackState.Playing)
                _output.Play();

            return;
        }

        _mixer = new MixingSampleProvider(OutputFormat)
        {
            ReadFully = true
        };
        _mixer.AddMixerInput(new KeepAliveSampleProvider(OutputFormat, KeepAliveAmplitude));

        _output = new WaveOutEvent
        {
            DesiredLatency = 90,
            NumberOfBuffers = 3
        };
        _output.Init(_mixer);
        _output.Play();
    }

    private static CachedSound GetSoundLocked(string fileName)
    {
        if (Cache.TryGetValue(fileName, out CachedSound? cached))
            return cached;

        string path = ResolveSoundPath(fileName);
        CachedSound sound = new(path, OutputFormat);
        Cache[fileName] = sound;
        return sound;
    }

    private static string ResolveSoundPath(string fileName)
    {
        string baseDir = AppContext.BaseDirectory;
        string outputPath = Path.Combine(baseDir, "Assets", "SFX", fileName);
        if (File.Exists(outputPath))
            return outputPath;

        string devPath = Path.Combine(Directory.GetCurrentDirectory(), "Assets", "SFX", fileName);
        return devPath;
    }

    private sealed class CachedSound
    {
        public CachedSound(string path, WaveFormat outputFormat)
        {
            using AudioFileReader reader = new(path);
            ISampleProvider provider = reader.ToSampleProvider();

            if (provider.WaveFormat.Channels == 1 && outputFormat.Channels == 2)
                provider = new MonoToStereoSampleProvider(provider);
            else if (provider.WaveFormat.Channels == 2 && outputFormat.Channels == 1)
                provider = new StereoToMonoSampleProvider(provider);

            if (provider.WaveFormat.SampleRate != outputFormat.SampleRate)
                provider = new WdlResamplingSampleProvider(provider, outputFormat.SampleRate);

            List<float> samples = new();
            float[] buffer = new float[outputFormat.SampleRate * outputFormat.Channels / 10];
            int read;
            while ((read = provider.Read(buffer, 0, buffer.Length)) > 0)
            {
                for (int i = 0; i < read; i++)
                    samples.Add(buffer[i]);
            }

            AudioData = samples.ToArray();
            WaveFormat = outputFormat;
        }

        public float[] AudioData { get; }
        public WaveFormat WaveFormat { get; }
    }

    private sealed class CachedSoundSampleProvider : ISampleProvider
    {
        private readonly CachedSound _sound;
        private long _position;

        public CachedSoundSampleProvider(CachedSound sound)
        {
            _sound = sound;
        }

        public WaveFormat WaveFormat => _sound.WaveFormat;

        public int Read(float[] buffer, int offset, int count)
        {
            long availableSamples = _sound.AudioData.Length - _position;
            int samplesToCopy = (int)Math.Min(availableSamples, count);
            Array.Copy(_sound.AudioData, _position, buffer, offset, samplesToCopy);
            _position += samplesToCopy;
            return samplesToCopy;
        }
    }

    private sealed class KeepAliveSampleProvider : ISampleProvider
    {
        private readonly WaveFormat _waveFormat;
        private readonly float _amplitude;
        private uint _state = 0x12345678;

        public KeepAliveSampleProvider(WaveFormat waveFormat, float amplitude)
        {
            _waveFormat = waveFormat;
            _amplitude = Math.Clamp(amplitude, 0f, 0.001f);
        }

        public WaveFormat WaveFormat => _waveFormat;

        public int Read(float[] buffer, int offset, int count)
        {
            for (int i = 0; i < count; i++)
            {
                _state = unchecked(_state * 1664525u + 1013904223u);
                buffer[offset + i] = ((_state & 1u) == 0 ? -_amplitude : _amplitude);
            }

            return count;
        }
    }
}
