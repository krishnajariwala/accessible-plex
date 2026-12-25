using System.IO;
using System.Speech.Synthesis;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using NAudio.Wave;
using AccessiblePlex.Models;

namespace AccessiblePlex.Services.Audio;

public sealed class AnnouncementService : IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly EarconService _earconService;
    private TextBlock? _liveRegionElement;
    private CancellationTokenSource? _speechCts;
    private readonly object _speechLock = new();

    public AnnouncementService(SettingsService settingsService, EarconService earconService)
    {
        _settingsService = settingsService;
        _earconService = earconService;
    }

    public event Action<string>? MessageAnnounced;

    public void AttachLiveRegion(TextBlock liveRegion)
    {
        _liveRegionElement = liveRegion;
    }

    public void Announce(string message, EarconCue? cue = null, bool forceDirectSpeech = false)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        if (cue.HasValue)
        {
            _earconService.Play(cue.Value);
        }

        MessageAnnounced?.Invoke(message);

        // Update WPF UIA LiveRegion so NVDA & JAWS speak the message natively.
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null)
        {
            dispatcher.BeginInvoke(() =>
            {
                if (_liveRegionElement is not null)
                {
                    // Toggle invisible suffix if identical so screen readers still announce repeats.
                    var textToSet = _liveRegionElement.Text == message ? message + " " : message;
                    _liveRegionElement.Text = textToSet;
                    var peer = FrameworkElementAutomationPeer.FromElement(_liveRegionElement)
                               ?? FrameworkElementAutomationPeer.CreatePeerForElement(_liveRegionElement);
                    peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
                }
            });
        }

        var settings = _settingsService.Current;
        if (forceDirectSpeech ||
            (settings.SoundMode == SoundRoutingMode.SeparateSoundCard &&
             settings.EnableDirectSpeechOnSoundCard))
        {
            SpeakToSoundCard(message, settings.SpeechSoundCardId, settings.SpeechRate, settings.SpeechVolume);
        }
    }

    public void SpeakToSoundCard(string message, string? deviceId, int rate, int volume)
    {
        CancellationToken token;
        lock (_speechLock)
        {
            _speechCts?.Cancel();
            _speechCts?.Dispose();
            _speechCts = new CancellationTokenSource();
            token = _speechCts.Token;
        }

        Task.Run(() =>
        {
            try
            {
                using var synth = new SpeechSynthesizer();
                synth.Rate = Math.Clamp(rate, -10, 10);
                synth.Volume = Math.Clamp(volume, 0, 100);

                using var ms = new MemoryStream();
                synth.SetOutputToWaveStream(ms);
                synth.Speak(message);

                if (token.IsCancellationRequested || ms.Length == 0)
                {
                    return;
                }

                ms.Position = 0;
                using var reader = new WaveFileReader(ms);
                using var output = EarconService.CreateWasapiOutput(deviceId);
                using var stopped = new ManualResetEventSlim(false);
                output.PlaybackStopped += (_, _) => stopped.Set();
                output.Init(reader);
                output.Play();

                while (!stopped.IsSet && !token.IsCancellationRequested)
                {
                    stopped.Wait(50, token);
                }

                if (token.IsCancellationRequested)
                {
                    output.Stop();
                }
            }
            catch (OperationCanceledException)
            {
                // Expected when superseded by a newer announcement.
            }
            catch
            {
                // Ignore TTS/device failures so UI navigation stays uninterrupted.
            }
        }, token);
    }

    public void Dispose()
    {
        lock (_speechLock)
        {
            _speechCts?.Cancel();
            _speechCts?.Dispose();
            _speechCts = null;
        }
    }
}
