using System.IO;
using System.Windows.Media.Imaging;
using AccessiblePlex.Models;
using AccessiblePlex.Services.Audio;
using AccessiblePlex.Services.Playback;
using AccessiblePlex.Services.Security;

namespace AccessiblePlex.Services.Ai;

public sealed class AudioDescriptionEngine : IDisposable
{
    private readonly SettingsService _settingsService;
    private readonly MpvPlayerService _player;
    private readonly AiVisionService _vision;
    private readonly PiperTtsService _tts;
    private readonly ExternalAdService _externalAd;
    private readonly EarconService _earcons;
    private readonly AnnouncementService _announcements;

    private CancellationTokenSource? _loopCts;
    private readonly List<string> _recentDescriptions = [];
    private byte[]? _lastFrameSample;
    private int _lastSpokenCueIndex = -1;
    private bool _describeInFlight;

    public bool IsContinuousAiAdActive { get; private set; }
    public string? ActiveExternalAdName => _externalAd.LoadedFilePath is null ? null : Path.GetFileName(_externalAd.LoadedFilePath);
    public event Action? StateChanged;

    public AudioDescriptionEngine(
        SettingsService settingsService,
        MpvPlayerService player,
        AiVisionService vision,
        PiperTtsService tts,
        ExternalAdService externalAd,
        EarconService earcons,
        AnnouncementService announcements)
    {
        _settingsService = settingsService;
        _player = player;
        _vision = vision;
        _tts = tts;
        _externalAd = externalAd;
        _earcons = earcons;
        _announcements = announcements;

        _player.StateChanged += OnPlayerStateChanged;
        _player.PlaybackEnded += (_, _) => StopAll();
    }

    public void StartForPlayback(bool itemHasEmbeddedAd)
    {
        _recentDescriptions.Clear();
        _lastFrameSample = null;
        _lastSpokenCueIndex = -1;

        var settings = _settingsService.Current;
        if (settings.EnableContinuousAiAd && !itemHasEmbeddedAd)
        {
            StartContinuousLoop();
        }
    }

    public async Task ToggleContinuousAiAdAsync()
    {
        if (IsContinuousAiAdActive)
        {
            StopContinuousLoop();
            _announcements.Announce("Continuous AI Audio Description off.", EarconCue.ToggleOff);
            return;
        }

        if (!_player.IsPlaying)
        {
            _announcements.Announce("Start playing a movie or show first to enable AI Audio Description.");
            return;
        }

        if (_settingsService.Current.AdOutputMode == AudioDescriptionOutputMode.MixIntoMovieAudio)
        {
            await _player.EnsureSharedModeForInMovieAdAsync();
        }

        StartContinuousLoop();
        _announcements.Announce("Continuous AI Audio Description on.", EarconCue.ToggleOn);
    }

    public async Task DescribeSceneNowAsync()
    {
        if (!_player.IsPlaying || _describeInFlight) return;

        _describeInFlight = true;
        var pausedForDescribe = false;
        try
        {
            var settings = _settingsService.Current;
            if (settings.AutoPauseOnDescribeScene && !_player.IsPaused)
            {
                await _player.TogglePauseAsync();
                pausedForDescribe = true;
            }
            else if (settings.AdOutputMode == AudioDescriptionOutputMode.MixIntoMovieAudio)
            {
                await _player.EnsureSharedModeForInMovieAdAsync();
            }

            _earcons.Play(EarconCue.OptionChanged);
            var jpeg = await _player.CaptureFrameJpegAsync();
            if (jpeg is null || jpeg.Length == 0)
            {
                _announcements.Announce("Could not capture current video frame.", EarconCue.Error);
                return;
            }

            var title = _player.CurrentItem?.DisplayTitle ?? "Current Video";
            var description = await _vision.DescribeFrameAsync(jpeg, title, _recentDescriptions, isContinuous: false);
            if (string.IsNullOrWhiteSpace(description))
            {
                _announcements.Announce("No description returned.", EarconCue.Error);
                return;
            }

            RememberDescription(description);
            await SpeakDescriptionAsync(description);
        }
        catch (Exception ex)
        {
            _announcements.Announce($"Audio Description error: {SecureCredentialStore.RedactSensitiveText(ex.Message)}", EarconCue.Error);
        }
        finally
        {
            if (pausedForDescribe && _player.IsPaused)
            {
                await _player.TogglePauseAsync();
            }
            _describeInFlight = false;
        }
    }

    public async Task LoadExternalAdFileAsync(string filePath)
    {
        var ext = Path.GetExtension(filePath).ToLowerInvariant();
        var settings = _settingsService.Current;
        if (ext is ".vtt" or ".srt")
        {
            _externalAd.LoadScriptFile(filePath);
            _lastSpokenCueIndex = -1;
            _announcements.Announce($"Loaded Audio Description script with {_externalAd.ScriptCues.Count} cues.", EarconCue.SignedIn);
        }
        else if (ext is ".mp3" or ".m4a" or ".wav" or ".aac" or ".flac")
        {
            if (settings.AdOutputMode == AudioDescriptionOutputMode.MixIntoMovieAudio)
            {
                await _player.LoadExternalAudioIntoMpvAsync(filePath);
                _announcements.Announce($"Loaded external Audio Description into movie audio: {Path.GetFileName(filePath)}", EarconCue.SignedIn);
            }
            else
            {
                _externalAd.LoadExternalAudio(filePath, settings.SpeechSoundCardId, (float)settings.AdSpeechVolume);
                _announcements.Announce($"Loaded external Audio Description on separate sound card (Atmos preserved): {Path.GetFileName(filePath)}", EarconCue.SignedIn);
            }
        }
        StateChanged?.Invoke();
    }

    public void StopAll()
    {
        StopContinuousLoop();
        _externalAd.Unload();
        _tts.StopSpeaking();
        StateChanged?.Invoke();
    }

    private void StartContinuousLoop()
    {
        StopContinuousLoop();
        IsContinuousAiAdActive = true;
        _loopCts = new CancellationTokenSource();
        var ct = _loopCts.Token;
        StateChanged?.Invoke();
        _ = Task.Run(() => ContinuousLoopAsync(ct), ct);
    }

    private void StopContinuousLoop()
    {
        IsContinuousAiAdActive = false;
        _loopCts?.Cancel();
        _loopCts?.Dispose();
        _loopCts = null;
        StateChanged?.Invoke();
    }

    private async Task ContinuousLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var interval = Math.Clamp(_settingsService.Current.AiAdIntervalSeconds, 4, 20);
                await Task.Delay(TimeSpan.FromSeconds(interval), ct);

                if (!_player.IsPlaying || _player.IsPaused || _describeInFlight)
                {
                    continue;
                }

                // Wait if dialogue subtitles are currently active so narration respects speech gaps.
                if (_player.DialogueActiveSinceUtc.HasValue &&
                    (DateTime.UtcNow - _player.DialogueActiveSinceUtc.Value).TotalSeconds < 1.8)
                {
                    continue;
                }

                var jpeg = await _player.CaptureFrameJpegAsync(ct);
                if (jpeg is null || jpeg.Length == 0) continue;

                // Skip static shots to avoid repetitive narration.
                var sample = SampleJpegBytes(jpeg);
                if (_lastFrameSample is not null && ComputeByteDifference(_lastFrameSample, sample) < 0.06)
                {
                    continue;
                }
                _lastFrameSample = sample;

                _describeInFlight = true;
                var title = _player.CurrentItem?.DisplayTitle ?? "Current Video";
                var desc = await _vision.DescribeFrameAsync(jpeg, title, _recentDescriptions, isContinuous: true, ct);
                if (!string.IsNullOrWhiteSpace(desc) && !_player.IsPaused && !ct.IsCancellationRequested)
                {
                    RememberDescription(desc);
                    await SpeakDescriptionAsync(desc, ct);
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                // Transient frame/network failure: keep continuous AD loop alive.
            }
            finally
            {
                _describeInFlight = false;
            }
        }
    }

    private async Task SpeakDescriptionAsync(string text, CancellationToken ct = default)
    {
        var settings = _settingsService.Current;
        var isMixMode = settings.AdOutputMode == AudioDescriptionOutputMode.MixIntoMovieAudio;
        var deviceId = isMixMode ? string.Empty : settings.SpeechSoundCardId;

        await _tts.SpeakAsync(
            text,
            deviceId,
            settings.AdSpeechVolume,
            settings.AdSpeechSpeed,
            onSpeakingStateChanged: async speaking =>
            {
                if (isMixMode)
                {
                    await _player.SetTemporaryDuckAsync(speaking, settings.DuckMovieVolumePercent);
                }
            },
            ct);
    }

    private void OnPlayerStateChanged()
    {
        if (!_player.IsPlaying) return;

        if (_externalAd.IsAudioTrackLoaded)
        {
            _externalAd.SyncToPlayback(_player.PositionSeconds, _player.IsPaused);
        }

        if (_externalAd.ScriptCues.Count > 0 && !_player.IsPaused)
        {
            var pos = _player.PositionSeconds;
            var idx = _externalAd.ScriptCues.FindIndex(c => pos >= c.StartSeconds && pos <= c.EndSeconds + 0.5);
            if (idx >= 0 && idx != _lastSpokenCueIndex)
            {
                _lastSpokenCueIndex = idx;
                _ = SpeakDescriptionAsync(_externalAd.ScriptCues[idx].Text);
            }
        }
    }

    private void RememberDescription(string text)
    {
        _recentDescriptions.Add(text);
        if (_recentDescriptions.Count > 6)
        {
            _recentDescriptions.RemoveAt(0);
        }
    }

    public static byte[] SampleJpegBytes(byte[] jpegBytes)
    {
        // Fast evenly-spaced signature for frame change detection without heavy decoding.
        const int buckets = 256;
        var sample = new byte[buckets];
        if (jpegBytes.Length == 0) return sample;
        for (var i = 0; i < buckets; i++)
        {
            var idx = (int)((long)i * jpegBytes.Length / buckets);
            sample[i] = jpegBytes[Math.Clamp(idx, 0, jpegBytes.Length - 1)];
        }
        return sample;
    }

    public static double ComputeByteDifference(byte[] a, byte[] b)
    {
        var len = Math.Min(a.Length, b.Length);
        if (len == 0) return 0;
        long totalDiff = 0;
        for (var i = 0; i < len; i++)
        {
            totalDiff += Math.Abs(a[i] - b[i]);
        }
        return (double)totalDiff / (len * 255.0);
    }

    public void Dispose() => StopAll();
}
