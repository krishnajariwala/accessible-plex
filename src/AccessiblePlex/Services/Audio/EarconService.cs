using System.Collections.Concurrent;
using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using AccessiblePlex.Models;

namespace AccessiblePlex.Services.Audio;

public enum EarconCue
{
    AppStartup,
    SignedIn,
    Connected,
    ToggleOn,
    ToggleOff,
    OptionChanged,
    PaneSwitch,
    NavigateOpen,
    NavigateBack,
    PlaybackStart,
    PlaybackPause,
    PlaybackStop,
    SkipMarkerAvailable,
    UpdateAvailable,
    SearchComplete,
    Error
}

public sealed class EarconService
{
    private const int SampleRate = 44100;
    private const int Channels = 2;
    private readonly SettingsService _settingsService;
    private readonly ConcurrentDictionary<EarconCue, byte[]> _wavCache = new();
    private readonly object _playLock = new();

    public EarconService(SettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    public void Play(EarconCue cue, string? overrideDeviceId = null, double? overrideVolume = null)
    {
        var settings = _settingsService.Current;
        if (overrideVolume is null && !settings.EnableEarcons)
        {
            return;
        }

        var volume = Math.Clamp(overrideVolume ?? settings.EarconVolume, 0.0, 1.0);
        if (volume <= 0.001)
        {
            return;
        }

        var deviceId = overrideDeviceId ?? (settings.SoundMode == SoundRoutingMode.SeparateSoundCard
            ? settings.SpeechSoundCardId
            : string.Empty);

        var wavBytes = GetOrBuildWav(cue);
        Task.Run(() => PlayWavBytes(wavBytes, deviceId, (float)volume, allowConcurrent: cue == EarconCue.AppStartup));
    }

    public bool UsesEmbeddedAsset(EarconCue cue)
    {
        var resName = $"AccessiblePlex.Assets.Earcons.{cue}.wav";
        return typeof(EarconService).Assembly.GetManifestResourceInfo(resName) is not null;
    }

    public byte[] GetOrBuildWav(EarconCue cue)
        => _wavCache.GetOrAdd(cue, c => LoadEmbeddedWav(c) ?? BuildCueWav(c));

    private static byte[]? LoadEmbeddedWav(EarconCue cue)
    {
        var resName = $"AccessiblePlex.Assets.Earcons.{cue}.wav";
        using var stream = typeof(EarconService).Assembly.GetManifestResourceStream(resName);
        if (stream is null)
        {
            return null;
        }
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        var bytes = ms.ToArray();
        return bytes.Length > 44 ? bytes : null;
    }

    private static byte[] BuildCueWav(EarconCue cue)
    {
        var samples = cue switch
        {
            // Warm ascending major triad arpeggio (C5-E5-G5-C6)
            EarconCue.AppStartup => MixSequence(
                (523.25, 0.00, 0.14, 0.35),
                (659.25, 0.08, 0.16, 0.32),
                (783.99, 0.16, 0.20, 0.34),
                (1046.50, 0.24, 0.30, 0.38)),

            EarconCue.SignedIn => MixSequence(
                (587.33, 0.00, 0.14, 0.36),
                (880.00, 0.11, 0.26, 0.40)),

            EarconCue.Connected => MixSequence(
                (493.88, 0.00, 0.11, 0.30),
                (739.99, 0.09, 0.20, 0.34)),

            EarconCue.ToggleOn => MixSequence(
                (523.25, 0.00, 0.065, 0.34),
                (783.99, 0.055, 0.11, 0.38)),

            EarconCue.ToggleOff => MixSequence(
                (740.00, 0.00, 0.065, 0.30),
                (493.88, 0.055, 0.11, 0.28)),

            EarconCue.OptionChanged => MixSequence(
                (659.25, 0.00, 0.06, 0.32)),

            EarconCue.PaneSwitch => MixSequence(
                (440.00, 0.00, 0.055, 0.26),
                (554.37, 0.035, 0.075, 0.26)),

            EarconCue.NavigateOpen => MixSequence(
                (466.16, 0.00, 0.06, 0.28),
                (698.46, 0.045, 0.09, 0.30)),

            EarconCue.NavigateBack => MixSequence(
                (659.25, 0.00, 0.06, 0.28),
                (440.00, 0.045, 0.09, 0.26)),

            EarconCue.PlaybackStart => MixSequence(
                (440.00, 0.00, 0.09, 0.34),
                (554.37, 0.06, 0.10, 0.34),
                (659.25, 0.12, 0.18, 0.38)),

            EarconCue.PlaybackPause => MixSequence(
                (587.33, 0.00, 0.09, 0.32),
                (440.00, 0.075, 0.14, 0.30)),

            EarconCue.PlaybackStop => MixSequence(
                (523.25, 0.00, 0.09, 0.30),
                (392.00, 0.07, 0.10, 0.28),
                (261.63, 0.14, 0.18, 0.28)),

            EarconCue.SkipMarkerAvailable => MixSequence(
                (880.00, 0.00, 0.10, 0.32),
                (1174.66, 0.10, 0.16, 0.36)),

            EarconCue.UpdateAvailable => MixSequence(
                (659.25, 0.00, 0.14, 0.34),
                (830.61, 0.14, 0.16, 0.36),
                (987.77, 0.28, 0.24, 0.38),
                (1318.51, 0.28, 0.22, 0.24)),

            EarconCue.SearchComplete => MixSequence(
                (783.99, 0.00, 0.12, 0.30),
                (987.77, 0.06, 0.18, 0.26)),

            EarconCue.Error => MixSequence(
                (246.94, 0.00, 0.14, 0.36),
                (196.00, 0.12, 0.22, 0.36)),

            _ => MixSequence((523.25, 0.00, 0.08, 0.30))
        };

        return EncodeStereoPcm16Wav(samples);
    }

    private static float[] MixSequence(params (double freq, double startSec, double durationSec, double gain)[] notes)
    {
        var totalSec = notes.Max(n => n.startSec + n.durationSec) + 0.02;
        var totalSamples = (int)Math.Ceiling(totalSec * SampleRate);
        var buffer = new float[totalSamples];

        foreach (var (freq, startSec, durationSec, gain) in notes)
        {
            var startIdx = (int)(startSec * SampleRate);
            var len = (int)(durationSec * SampleRate);
            var attack = Math.Max(1, (int)(0.008 * SampleRate));
            var release = Math.Max(1, (int)(Math.Min(durationSec * 0.65, 0.12) * SampleRate));

            for (var i = 0; i < len && (startIdx + i) < buffer.Length; i++)
            {
                double env = 1.0;
                if (i < attack)
                {
                    env = (double)i / attack;
                }
                else if (i > len - release)
                {
                    env = (double)(len - i) / release;
                    env = env * env; // Smooth exponential-like release
                }

                var t = (double)i / SampleRate;
                // Fundamental + subtle second harmonic for warm, clear tone
                var wave = Math.Sin(2.0 * Math.PI * freq * t)
                         + 0.18 * Math.Sin(2.0 * Math.PI * freq * 2.0 * t);
                buffer[startIdx + i] += (float)(wave * 0.78 * gain * env);
            }
        }

        // Soft clip protection
        for (var i = 0; i < buffer.Length; i++)
        {
            buffer[i] = Math.Clamp(buffer[i], -0.95f, 0.95f);
        }

        return buffer;
    }

    public static byte[] EncodeStereoPcm16Wav(float[] monoSamples)
    {
        var dataLength = monoSamples.Length * Channels * 2;
        using var ms = new MemoryStream(44 + dataLength);
        using var bw = new BinaryWriter(ms);

        bw.Write("RIFF"u8);
        bw.Write(36 + dataLength);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16); // PCM chunk size
        bw.Write((short)1); // PCM format
        bw.Write((short)Channels);
        bw.Write(SampleRate);
        bw.Write(SampleRate * Channels * 2);
        bw.Write((short)(Channels * 2));
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataLength);

        foreach (var sample in monoSamples)
        {
            var pcm = (short)Math.Clamp(sample * short.MaxValue, short.MinValue, short.MaxValue);
            bw.Write(pcm); // Left
            bw.Write(pcm); // Right
        }

        bw.Flush();
        return ms.ToArray();
    }

    private void PlayWavBytes(byte[] wavBytes, string? deviceId, float volume, bool allowConcurrent)
    {
        try
        {
            if (allowConcurrent)
            {
                PlayWavCore(wavBytes, deviceId, volume);
                return;
            }
            lock (_playLock)
            {
                PlayWavCore(wavBytes, deviceId, volume);
            }
        }
        catch
        {
            // Never crash the app if an audio endpoint is locked in exclusive mode or unplugged.
        }
    }

    private static void PlayWavCore(byte[] wavBytes, string? deviceId, float volume)
    {
        using var ms = new MemoryStream(wavBytes);
        using var reader = new WaveFileReader(ms);
        var volumeProvider = new VolumeSampleProviderWrapper(reader.ToSampleProvider(), volume);

        using var output = CreateWasapiOutput(deviceId);
        using var done = new ManualResetEventSlim(false);
        output.PlaybackStopped += (_, _) => done.Set();
        output.Init(volumeProvider);
        output.Play();
        done.Wait(TimeSpan.FromSeconds(8));
    }

    internal static WasapiOut CreateWasapiOutput(string? deviceId)
    {
        if (!string.IsNullOrWhiteSpace(deviceId))
        {
            try
            {
                using var enumerator = new MMDeviceEnumerator();
                var device = enumerator.GetDevice(deviceId);
                if (device.State == DeviceState.Active)
                {
                    return new WasapiOut(device, AudioClientShareMode.Shared, false, 60);
                }
            }
            catch
            {
                // Fall back to Windows default multimedia device.
            }
        }

        return new WasapiOut(AudioClientShareMode.Shared, false, 60);
    }

    private sealed class VolumeSampleProviderWrapper : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly float _volume;

        public VolumeSampleProviderWrapper(ISampleProvider source, float volume)
        {
            _source = source;
            _volume = volume;
        }

        public WaveFormat WaveFormat => _source.WaveFormat;

        public int Read(float[] buffer, int offset, int count)
        {
            var read = _source.Read(buffer, offset, count);
            for (var i = 0; i < read; i++)
            {
                buffer[offset + i] *= _volume;
            }
            return read;
        }
    }
}
