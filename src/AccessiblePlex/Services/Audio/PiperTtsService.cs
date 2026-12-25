using System.Diagnostics;
using System.IO;
using System.Speech.Synthesis;
using System.Text;
using NAudio.Wave;
using AccessiblePlex.Models;

namespace AccessiblePlex.Services.Audio;

public sealed class PiperTtsService : IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly object _playLock = new();
    private CancellationTokenSource? _activeCts;

    public PiperTtsService(SettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    public static (string? ExePath, string? ModelPath) FindPiperAssets()
    {
        var roots = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "tools", "piper"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "tools", "piper")),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AccessiblePlex", "tools", "piper")
        };

        foreach (var root in roots)
        {
            var exe = Path.Combine(root, "piper.exe");
            var model = Path.Combine(root, "voices", "en_US-lessac-medium.onnx");
            if (File.Exists(exe) && File.Exists(model))
            {
                return (exe, model);
            }
            if (File.Exists(exe) && Directory.Exists(Path.Combine(root, "voices")))
            {
                var anyOnnx = Directory.GetFiles(Path.Combine(root, "voices"), "*.onnx").FirstOrDefault();
                if (anyOnnx is not null)
                {
                    return (exe, anyOnnx);
                }
            }
        }
        return (null, null);
    }

    public bool IsNeuralVoiceAvailable
    {
        get
        {
            var (exe, model) = FindPiperAssets();
            return exe is not null && model is not null;
        }
    }

    public async Task<byte[]?> SynthesizeWithPiperAsync(string text, double speed = 1.0, CancellationToken ct = default)
    {
        var (exe, model) = FindPiperAssets();
        if (exe is null || model is null || string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var tempWav = Path.Combine(Path.GetTempPath(), $"aplex-piper-{Guid.NewGuid():N}.wav");
        try
        {
            var lengthScale = Math.Clamp(1.0 / Math.Clamp(speed, 0.6, 1.8), 0.55, 1.65);
            var psi = new ProcessStartInfo
            {
                FileName = exe,
                WorkingDirectory = Path.GetDirectoryName(exe) ?? string.Empty,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("--model");
            psi.ArgumentList.Add(model);
            psi.ArgumentList.Add("--length_scale");
            psi.ArgumentList.Add(lengthScale.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            psi.ArgumentList.Add("--output_file");
            psi.ArgumentList.Add(tempWav);

            using var proc = Process.Start(psi);
            if (proc is null) return null;

            await using (var stdin = new StreamWriter(proc.StandardInput.BaseStream, new UTF8Encoding(false)))
            {
                await stdin.WriteLineAsync(text.Trim());
            }

            await proc.WaitForExitAsync(ct);
            if (proc.ExitCode != 0 || !File.Exists(tempWav))
            {
                return null;
            }
            var bytes = await File.ReadAllBytesAsync(tempWav, ct);
            return bytes.Length > 44 ? bytes : null;
        }
        catch
        {
            return null;
        }
        finally
        {
            try { if (File.Exists(tempWav)) File.Delete(tempWav); } catch { }
        }
    }

    public static byte[] SynthesizeWithSapi(string text, double speed = 1.0)
    {
        using var synth = new SpeechSynthesizer();
        var rate = (int)Math.Clamp(Math.Round((speed - 1.0) * 8.0), -10, 10);
        synth.Rate = rate;
        synth.Volume = 100;
        using var ms = new MemoryStream();
        synth.SetOutputToWaveStream(ms);
        synth.Speak(text);
        return ms.ToArray();
    }

    public async Task SpeakAsync(
        string text,
        string? targetDeviceId,
        double volume,
        double speed,
        Func<bool, Task>? onSpeakingStateChanged = null,
        CancellationToken externalCt = default)
    {
        if (string.IsNullOrWhiteSpace(text)) return;

        CancellationToken ct;
        lock (_playLock)
        {
            _activeCts?.Cancel();
            _activeCts?.Dispose();
            _activeCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
            ct = _activeCts.Token;
        }

        byte[]? wavBytes = null;
        if (_settingsService.Current.AdVoiceEngine == AdVoiceEngine.PiperNeural && IsNeuralVoiceAvailable)
        {
            wavBytes = await SynthesizeWithPiperAsync(text, speed, ct);
        }

        if (ct.IsCancellationRequested) return;

        if (wavBytes is null || wavBytes.Length <= 44)
        {
            wavBytes = await Task.Run(() => SynthesizeWithSapi(text, speed), ct);
        }

        if (ct.IsCancellationRequested || wavBytes.Length <= 44) return;

        try
        {
            if (onSpeakingStateChanged is not null)
            {
                await onSpeakingStateChanged(true);
            }

            await Task.Run(() => PlayWav(wavBytes, targetDeviceId, (float)Math.Clamp(volume, 0.05, 1.0), ct), ct);
        }
        catch (OperationCanceledException)
        {
            // Cancelled cleanly.
        }
        finally
        {
            if (onSpeakingStateChanged is not null)
            {
                try { await onSpeakingStateChanged(false); } catch { }
            }
        }
    }

    public void StopSpeaking()
    {
        lock (_playLock)
        {
            _activeCts?.Cancel();
        }
    }

    private static void PlayWav(byte[] wavBytes, string? deviceId, float volume, CancellationToken ct)
    {
        using var ms = new MemoryStream(wavBytes);
        using var reader = new WaveFileReader(ms);
        var volProvider = new SimpleVolumeProvider(reader.ToSampleProvider(), volume);
        using var output = EarconService.CreateWasapiOutput(deviceId);
        using var done = new ManualResetEventSlim(false);
        output.PlaybackStopped += (_, _) => done.Set();
        output.Init(volProvider);
        output.Play();

        while (!done.IsSet && !ct.IsCancellationRequested)
        {
            done.Wait(40, ct);
        }

        if (ct.IsCancellationRequested)
        {
            output.Stop();
        }
    }

    public void Dispose()
    {
        lock (_playLock)
        {
            _activeCts?.Cancel();
            _activeCts?.Dispose();
            _activeCts = null;
        }
    }

    private sealed class SimpleVolumeProvider : ISampleProvider
    {
        private readonly ISampleProvider _source;
        private readonly float _gain;

        public SimpleVolumeProvider(ISampleProvider source, float gain)
        {
            _source = source;
            _gain = gain;
        }

        public WaveFormat WaveFormat => _source.WaveFormat;

        public int Read(float[] buffer, int offset, int count)
        {
            var n = _source.Read(buffer, offset, count);
            for (var i = 0; i < n; i++) buffer[offset + i] *= _gain;
            return n;
        }
    }
}
