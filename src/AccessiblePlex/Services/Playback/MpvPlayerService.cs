using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using AccessiblePlex.Models;
using AccessiblePlex.Services.Audio;
using AccessiblePlex.Services.Plex;

namespace AccessiblePlex.Services.Playback;

public sealed class MpvPlayerService : IAsyncDisposable
{
    private readonly SettingsService _settingsService;
    private readonly PlexTimelineService _timelineService;
    private readonly EarconService _earconService;
    private readonly AnnouncementService _announcements;

    private Process? _process;
    private MpvIpcClient? _ipc;
    private string? _pipeName;
    private PlexMediaItem? _currentItem;
    private PlexServer? _currentServer;
    private DateTime _lastTimelineReportUtc = DateTime.MinValue;
    private string? _lastAnnouncedMarkerKey;
    private bool _userStopped;
    private bool _bitstreamVolumeNoteShown;
    private bool _ignoreNextVolumeEvent;
    private bool _ignoreNextMuteEvent;
    private bool _initialVolumeObserved;
    private object? _savedAidBeforePause;
    private bool _audioReleasedForPause;
    private readonly SemaphoreSlim _pauseReleaseLock = new(1, 1);

    public MpvPlayerService(
        SettingsService settingsService,
        PlexTimelineService timelineService,
        EarconService earconService,
        AnnouncementService announcements)
    {
        _settingsService = settingsService;
        _timelineService = timelineService;
        _earconService = earconService;
        _announcements = announcements;
    }

    public bool IsPlaying => _currentItem is not null && _ipc?.IsConnected == true;
    public bool IsPaused { get; private set; }
    public bool IsFullscreen { get; private set; } = true;
    public bool IsAudioExclusiveActive { get; private set; }
    public double PositionSeconds { get; private set; }
    public double DurationSeconds { get; private set; }
    public double PlaybackSpeed { get; private set; } = 1.0;
    public double AudioDelaySeconds { get; private set; }
    public double SubDelaySeconds { get; private set; }
    public double Volume { get; private set; } = 100;
    public bool IsMuted { get; private set; }
    public bool IsBitstreaming { get; private set; }
    public string ActiveAudioCodec { get; private set; } = string.Empty;
    public DateTime? DialogueActiveSinceUtc { get; private set; }
    private double? _volumeBeforeDuck;

    public static double ClampVolume(double value) => Math.Clamp(Math.Round(value), 0, 130);
    public PlexMarker? ActiveMarker { get; private set; }
    public PlexMediaItem? CurrentItem => _currentItem;

    public event Action? StateChanged;
    public event Action<PlexMediaItem?, bool>? PlaybackEnded; // item, reachedEof

    public async Task<IReadOnlyList<MpvAudioDevice>> QueryAudioDevicesAsync(CancellationToken ct = default)
    {
        var mpvPath = MpvLocator.FindMpvPath(_settingsService.Current.MpvPath);
        if (mpvPath is null)
        {
            return [new MpvAudioDevice("auto", "System Default (mpv not found)")];
        }

        var tempPipe = $"accessible-plex-probe-{Guid.NewGuid():N}";
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = mpvPath,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };
        proc.StartInfo.ArgumentList.Add("--idle=yes");
        proc.StartInfo.ArgumentList.Add("--no-terminal");
        proc.StartInfo.ArgumentList.Add("--force-window=no");
        proc.StartInfo.ArgumentList.Add("--ao=wasapi");
        proc.StartInfo.ArgumentList.Add($"--input-ipc-server=\\\\.\\pipe\\{tempPipe}");

        try
        {
            proc.Start();
            await using var ipc = new MpvIpcClient(tempPipe);
            await ipc.ConnectAsync(TimeSpan.FromSeconds(5), ct);
            var data = await ipc.GetPropertyAsync("audio-device-list", ct);
            var devices = MpvIpcClient.ParseAudioDeviceList(data);
            await ipc.SendCommandAsync(["quit"], ct);
            return devices.Count > 0 ? devices : [new MpvAudioDevice("auto", "System Default (Auto)")];
        }
        catch
        {
            return [new MpvAudioDevice("auto", "System Default (Auto)")];
        }
        finally
        {
            try
            {
                if (!proc.HasExited) proc.Kill(entireProcessTree: true);
            }
            catch { }
        }
    }

    public async Task PlayMediaAsync(
        PlexServer server,
        PlexMediaItem item,
        PlexMediaVersion version,
        PlexPart part,
        long startOffsetMs = 0,
        int? audioStreamIndex = null,
        int? subtitleStreamIndex = null,
        CancellationToken ct = default)
    {
        var url = PlexLibraryService.BuildDirectPlayUrl(server, part);
        await StartMpvIfNeededAsync(isAudioOnly: item.IsAudio, ct);
        if (_ipc is null)
        {
            throw new InvalidOperationException("Failed to connect to mpv IPC.");
        }

        _currentServer = server;
        _currentItem = item;
        _userStopped = false;
        _bitstreamVolumeNoteShown = false;
        _initialVolumeObserved = false;
        _savedAidBeforePause = null;
        _audioReleasedForPause = false;
        _lastAnnouncedMarkerKey = null;
        ActiveMarker = null;
        PositionSeconds = startOffsetMs / 1000.0;
        DurationSeconds = (part.DurationMs > 0 ? part.DurationMs : item.DurationMs) / 1000.0;
        IsPaused = false;
        PlaybackSpeed = 1.0;
        AudioDelaySeconds = 0;
        SubDelaySeconds = 0;

        var settings = _settingsService.Current;
        IsAudioExclusiveActive = settings.EnableWasapiExclusive;

        // Pass auth token strictly through IPC HTTP headers (never in CLI args or URL).
        await _ipc.SetPropertyAsync("http-header-fields", new[]
        {
            $"X-Plex-Token: {server.AccessToken}",
            $"X-Plex-Client-Identifier: {settings.ClientIdentifier}"
        }, ct);

        await _ipc.SetPropertyAsync("force-media-title", item.DisplayTitle, ct);
        await _ipc.SetPropertyAsync("audio-device", string.IsNullOrWhiteSpace(settings.MovieAudioDeviceId) ? "auto" : settings.MovieAudioDeviceId, ct);
        await _ipc.SetPropertyAsync("audio-exclusive", settings.EnableWasapiExclusive, ct);
        await _ipc.SetPropertyAsync("audio-spdif", settings.EnableAudioPassthrough ? "ac3,eac3,dts,dts-hd,truehd" : "", ct);
        await _ipc.SetPropertyAsync("fullscreen", !item.IsAudio, ct);
        await _ipc.SetPropertyAsync("vid", item.IsAudio ? "no" : "auto", ct);
        IsFullscreen = !item.IsAudio;

        var startSec = startOffsetMs > 0 ? startOffsetMs / 1000.0 : 0.0;
        await _ipc.SetPropertyAsync("start", startSec > 1 ? $"{startSec:0.###}" : "0", ct);

        if (audioStreamIndex.HasValue && audioStreamIndex.Value > 0)
        {
            await _ipc.SetPropertyAsync("aid", audioStreamIndex.Value, ct);
        }
        if (subtitleStreamIndex.HasValue)
        {
            await _ipc.SetPropertyAsync("sid", subtitleStreamIndex.Value <= 0 ? "no" : subtitleStreamIndex.Value, ct);
        }

        await _ipc.SendCommandAsync(["loadfile", url, "replace"], ct);
        await _ipc.SetPropertyAsync("pause", false, ct);

        _earconService.Play(EarconCue.PlaybackStart);
        _announcements.Announce($"Playing {item.DisplayTitle}");
        await _timelineService.ReportAsync(server, item, "playing", startOffsetMs, item.DurationMs, ct);
        _lastTimelineReportUtc = DateTime.UtcNow;
        StateChanged?.Invoke();
    }

    public async Task PlayLocalFileAsync(string title, string filePath, bool isAudioOnly = false, CancellationToken ct = default)
    {
        await StartMpvIfNeededAsync(isAudioOnly, ct);
        if (_ipc is null) return;

        _currentServer = null;
        _currentItem = null;
        _userStopped = false;
        _bitstreamVolumeNoteShown = false;
        _initialVolumeObserved = false;
        _savedAidBeforePause = null;
        _audioReleasedForPause = false;
        IsPaused = false;
        PositionSeconds = 0;
        DurationSeconds = 0;
        IsFullscreen = !isAudioOnly;

        var settings = _settingsService.Current;
        IsAudioExclusiveActive = settings.EnableWasapiExclusive;
        await _ipc.SetPropertyAsync("force-media-title", title, ct);
        await _ipc.SetPropertyAsync("audio-device", string.IsNullOrWhiteSpace(settings.MovieAudioDeviceId) ? "auto" : settings.MovieAudioDeviceId, ct);
        await _ipc.SetPropertyAsync("audio-exclusive", settings.EnableWasapiExclusive, ct);
        await _ipc.SetPropertyAsync("audio-spdif", settings.EnableAudioPassthrough ? "ac3,eac3,dts,dts-hd,truehd" : "", ct);
        await _ipc.SetPropertyAsync("fullscreen", !isAudioOnly, ct);
        await _ipc.SetPropertyAsync("vid", isAudioOnly ? "no" : "auto", ct);
        await _ipc.SendCommandAsync(["loadfile", filePath, "replace"], ct);
        _earconService.Play(EarconCue.PlaybackStart);
        _announcements.Announce($"Playing offline file {title}");
        StateChanged?.Invoke();
    }

    private async Task StartMpvIfNeededAsync(bool isAudioOnly, CancellationToken ct)
    {
        if (_ipc?.IsConnected == true && _process is { HasExited: false })
        {
            return;
        }

        await ShutdownMpvAsync();

        var mpvPath = MpvLocator.FindMpvPath(_settingsService.Current.MpvPath)
            ?? throw new FileNotFoundException("mpv.exe was not found. Install shinchiro.mpv or set the mpv path in Settings.");

        var settings = _settingsService.Current;
        _pipeName = $"accessible-plex-mpv-{Guid.NewGuid():N}";

        var psi = new ProcessStartInfo
        {
            FileName = mpvPath,
            UseShellExecute = false,
            CreateNoWindow = false
        };

        psi.ArgumentList.Add("--idle=yes");
        psi.ArgumentList.Add($"--input-ipc-server=\\\\.\\pipe\\{_pipeName}");
        psi.ArgumentList.Add("--keep-open=no");
        psi.ArgumentList.Add("--sub-auto=no");

        var inputConfPath = EnsureMpvInputConf();
        if (!string.IsNullOrWhiteSpace(inputConfPath))
        {
            psi.ArgumentList.Add($"--input-conf={inputConfPath}");
        }

        // Modern video rendering (4K HDR10, HLG, Dolby Vision P5/7/8, AV1, HEVC)
        psi.ArgumentList.Add("--vo=gpu-next");
        psi.ArgumentList.Add("--gpu-api=d3d11");
        psi.ArgumentList.Add("--scale=ewa_lanczossharp");
        psi.ArgumentList.Add("--dscale=mitchell");
        psi.ArgumentList.Add(settings.EnableHardwareDecoding ? "--hwdec=auto-safe" : "--hwdec=no");
        psi.ArgumentList.Add(settings.EnableHdrPassthrough ? "--target-colorspace-hint=yes" : "--target-colorspace-hint=no");

        // Raw uncompressed audio + full Dolby Atmos / TrueHD / DTS-HD bitstreaming
        psi.ArgumentList.Add("--ao=wasapi");
        psi.ArgumentList.Add("--audio-channels=auto-safe");
        psi.ArgumentList.Add($"--audio-device={(string.IsNullOrWhiteSpace(settings.MovieAudioDeviceId) ? "auto" : settings.MovieAudioDeviceId)}");
        psi.ArgumentList.Add(settings.EnableWasapiExclusive ? "--audio-exclusive=yes" : "--audio-exclusive=no");
        if (settings.EnableAudioPassthrough)
        {
            psi.ArgumentList.Add("--audio-spdif=ac3,eac3,dts,dts-hd,truehd");
        }
        if (isAudioOnly)
        {
            psi.ArgumentList.Add("--vid=no");
        }

        _process = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start mpv.exe.");
        _ipc = new MpvIpcClient(_pipeName);
        _ipc.PropertyChanged += OnPropertyChanged;
        _ipc.EndOfFile += OnEndOfFile;
        _ipc.Disconnected += OnDisconnected;

        await _ipc.ConnectAsync(TimeSpan.FromSeconds(8), ct);
        await _ipc.ObservePropertyAsync(1, "time-pos", ct);
        await _ipc.ObservePropertyAsync(2, "duration", ct);
        await _ipc.ObservePropertyAsync(3, "pause", ct);
        await _ipc.ObservePropertyAsync(4, "audio-codec-name", ct);
        await _ipc.ObservePropertyAsync(5, "fullscreen", ct);
        await _ipc.ObservePropertyAsync(6, "volume", ct);
        await _ipc.ObservePropertyAsync(7, "mute", ct);
        await _ipc.ObservePropertyAsync(8, "audio-out-params/format", ct);
        await _ipc.ObservePropertyAsync(9, "sub-text", ct);
    }

    private static string? EnsureMpvInputConf()
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "AccessiblePlex");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "mpv-input.conf");
            const string content = """
                # Managed by Accessible Plex
                Ctrl+UP add volume 5
                Ctrl+DOWN add volume -5
                m cycle mute
                """;
            File.WriteAllText(path, content);
            return path;
        }
        catch
        {
            return null;
        }
    }

    public async Task TogglePauseAsync()
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        var nextPause = !IsPaused;
        IsPaused = nextPause;
        await _ipc.SetPropertyAsync("pause", nextPause);
        await HandlePauseAudioReleaseAsync(nextPause);
        await ReportTimelineNowAsync(nextPause ? "paused" : "playing");
        StateChanged?.Invoke();
    }

    private async Task HandlePauseAudioReleaseAsync(bool paused)
    {
        if (_ipc is null || !_ipc.IsConnected) return;

        await _pauseReleaseLock.WaitAsync();
        try
        {
            if (_ipc is null || !_ipc.IsConnected) return;
            var settings = _settingsService.Current;
            var shouldRelease = settings.SoundMode == SoundRoutingMode.ReleaseOnPause && settings.EnableWasapiExclusive;

            if (paused)
            {
                if (shouldRelease && !_audioReleasedForPause)
                {
                    var currentAid = await _ipc.GetPropertyAsync("aid");
                    _savedAidBeforePause = (currentAid is JsonValue av && av.TryGetValue<int>(out var aidInt) && aidInt > 0)
                        ? aidInt
                        : "auto";

                    // Actually close WASAPI Exclusive IAudioClient so NVDA/JAWS can speak on HDMI immediately.
                    await _ipc.SetPropertyAsync("aid", "no");
                    _audioReleasedForPause = true;
                    IsAudioExclusiveActive = false;
                    StateChanged?.Invoke();

                    await Task.Delay(80);
                    _earconService.Play(EarconCue.PlaybackPause);
                    _announcements.Announce("Paused. Audio released.");
                }
                else
                {
                    _earconService.Play(EarconCue.PlaybackPause);
                    _announcements.Announce("Paused");
                }
            }
            else
            {
                if (_audioReleasedForPause)
                {
                    await _ipc.SetPropertyAsync("audio-exclusive", settings.EnableWasapiExclusive);
                    await _ipc.SetPropertyAsync("aid", _savedAidBeforePause ?? "auto");
                    _audioReleasedForPause = false;
                    _savedAidBeforePause = null;
                    IsAudioExclusiveActive = settings.EnableWasapiExclusive;
                    StateChanged?.Invoke();
                }

                _earconService.Play(EarconCue.PlaybackStart);
                _announcements.Announce("Resumed");
            }
        }
        finally
        {
            _pauseReleaseLock.Release();
        }
    }

    public async Task SeekRelativeAsync(double deltaSeconds)
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        await _ipc.SendCommandAsync(["seek", deltaSeconds, "relative"]);
        var target = Math.Clamp(PositionSeconds + deltaSeconds, 0, Math.Max(0, DurationSeconds));
        _earconService.Play(EarconCue.OptionChanged);
        _announcements.Announce($"Seeked to {PlexMediaItem.FormatTime((long)(target * 1000))}");
        await ReportTimelineNowAsync(IsPaused ? "paused" : "playing");
    }

    public async Task SeekAbsoluteAsync(double positionSeconds)
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        await _ipc.SendCommandAsync(["seek", Math.Max(0, positionSeconds), "absolute"]);
        _earconService.Play(EarconCue.OptionChanged);
        _announcements.Announce($"Jumped to {PlexMediaItem.FormatTime((long)(positionSeconds * 1000))}");
        await ReportTimelineNowAsync(IsPaused ? "paused" : "playing");
    }

    public async Task SetAudioTrackAsync(int mpvTrackId, string description)
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        if (_audioReleasedForPause)
        {
            // Keep HDMI released while paused; apply new track when resumed.
            _savedAidBeforePause = mpvTrackId;
            _earconService.Play(EarconCue.OptionChanged);
            _announcements.Announce($"Audio track queued for resume: {description}");
            return;
        }
        await _ipc.SetPropertyAsync("aid", mpvTrackId);
        _earconService.Play(EarconCue.OptionChanged);
        _announcements.Announce($"Audio track: {description}");
    }

    public async Task SetSubtitleTrackAsync(int? mpvTrackId, string description)
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        await _ipc.SetPropertyAsync("sid", mpvTrackId.HasValue && mpvTrackId.Value > 0 ? mpvTrackId.Value : "no");
        _earconService.Play(EarconCue.OptionChanged);
        _announcements.Announce($"Subtitles: {description}");
    }

    public async Task<byte[]?> CaptureFrameJpegAsync(CancellationToken ct = default)
    {
        if (_ipc is null || !_ipc.IsConnected) return null;
        var tempFile = Path.Combine(Path.GetTempPath(), $"aplex-frame-{Guid.NewGuid():N}.jpg");
        try
        {
            await _ipc.SendCommandAsync(["screenshot-to-file", tempFile, "video"], ct);
            if (!File.Exists(tempFile)) return null;
            return await File.ReadAllBytesAsync(tempFile, ct);
        }
        catch
        {
            return null;
        }
        finally
        {
            try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
        }
    }

    public async Task EnsureSharedModeForInMovieAdAsync()
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        if (IsAudioExclusiveActive || IsBitstreaming)
        {
            await _ipc.SetPropertyAsync("audio-exclusive", false);
            await _ipc.SetPropertyAsync("audio-spdif", "");
            await _ipc.SendCommandAsync(["ao-reload"]);
            IsAudioExclusiveActive = false;
            IsBitstreaming = false;
            StateChanged?.Invoke();
        }
    }

    public async Task LoadExternalAudioIntoMpvAsync(string filePath)
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        await EnsureSharedModeForInMovieAdAsync();
        await _ipc.SendCommandAsync(["audio-add", filePath, "select"]);
    }

    public async Task SetTemporaryDuckAsync(bool ducked, int duckVolumePercent)
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        if (ducked)
        {
            if (_volumeBeforeDuck is null)
            {
                _volumeBeforeDuck = Volume;
                var target = ClampVolume(Volume * Math.Clamp(duckVolumePercent, 15, 90) / 100.0);
                _ignoreNextVolumeEvent = true;
                await _ipc.SetPropertyAsync("volume", target);
            }
        }
        else if (_volumeBeforeDuck.HasValue)
        {
            var restore = _volumeBeforeDuck.Value;
            _volumeBeforeDuck = null;
            _ignoreNextVolumeEvent = true;
            await _ipc.SetPropertyAsync("volume", restore);
        }
    }

    public async Task AdjustVolumeAsync(double delta)
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        var next = ClampVolume(Volume + delta);
        Volume = next;
        _ignoreNextVolumeEvent = true;
        await _ipc.SetPropertyAsync("volume", next);
        AnnounceVolumeChange(next);
        StateChanged?.Invoke();
    }

    public async Task ToggleMuteAsync()
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        var next = !IsMuted;
        IsMuted = next;
        _ignoreNextMuteEvent = true;
        await _ipc.SetPropertyAsync("mute", next);
        _earconService.Play(next ? EarconCue.ToggleOff : EarconCue.ToggleOn);
        _announcements.Announce(next ? "Muted" : "Unmuted");
        StateChanged?.Invoke();
    }

    private void AnnounceVolumeChange(double volume)
    {
        _earconService.Play(EarconCue.OptionChanged);
        var msg = $"Volume {volume:0}%";
        if (IsBitstreaming && !_bitstreamVolumeNoteShown)
        {
            _bitstreamVolumeNoteShown = true;
            msg += " — note: raw bitstream Atmos volume is controlled by your TV or receiver";
        }
        _announcements.Announce(msg);
    }

    public async Task AdjustAudioDelayAsync(double deltaSeconds)
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        AudioDelaySeconds = Math.Round(AudioDelaySeconds + deltaSeconds, 3);
        await _ipc.SetPropertyAsync("audio-delay", AudioDelaySeconds);
        _earconService.Play(EarconCue.OptionChanged);
        _announcements.Announce($"Audio delay {AudioDelaySeconds * 1000:0} milliseconds");
    }

    public async Task AdjustSubtitleDelayAsync(double deltaSeconds)
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        SubDelaySeconds = Math.Round(SubDelaySeconds + deltaSeconds, 3);
        await _ipc.SetPropertyAsync("sub-delay", SubDelaySeconds);
        _earconService.Play(EarconCue.OptionChanged);
        _announcements.Announce($"Subtitle delay {SubDelaySeconds * 1000:0} milliseconds");
    }

    public async Task CycleSpeedAsync()
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        double[] speeds = [0.75, 1.0, 1.25, 1.5, 1.75, 2.0];
        var nextIdx = (Array.FindIndex(speeds, s => Math.Abs(s - PlaybackSpeed) < 0.05) + 1) % speeds.Length;
        PlaybackSpeed = speeds[nextIdx];
        await _ipc.SetPropertyAsync("speed", PlaybackSpeed);
        _earconService.Play(EarconCue.OptionChanged);
        _announcements.Announce($"Playback speed {PlaybackSpeed:0.##}x");
    }

    public async Task ToggleAudioExclusiveAsync()
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        var next = !IsAudioExclusiveActive;
        await _ipc.SetPropertyAsync("audio-exclusive", next);
        if (!_audioReleasedForPause)
        {
            await _ipc.SendCommandAsync(["ao-reload"]);
        }
        IsAudioExclusiveActive = next;
        _earconService.Play(next ? EarconCue.ToggleOn : EarconCue.ToggleOff);
        _announcements.Announce(next ? "WASAPI Exclusive enabled for passthrough audio" : "WASAPI Exclusive released for shared audio");
        StateChanged?.Invoke();
    }

    public async Task ToggleFullscreenAsync()
    {
        if (_ipc is null || !_ipc.IsConnected) return;
        IsFullscreen = !IsFullscreen;
        await _ipc.SetPropertyAsync("fullscreen", IsFullscreen);
        _earconService.Play(EarconCue.OptionChanged);
        _announcements.Announce(IsFullscreen ? "Fullscreen on" : "Windowed mode");
        StateChanged?.Invoke();
    }

    public async Task SkipActiveMarkerAsync()
    {
        if (ActiveMarker is null)
        {
            _announcements.Announce("No intro or credits marker at the current time.");
            return;
        }
        var label = ActiveMarker.Label;
        await SeekAbsoluteAsync(ActiveMarker.EndTimeOffsetMs / 1000.0);
        _announcements.Announce($"Skipped {(label == "Skip Credits" ? "credits" : "intro")}");
    }

    public void AnnounceStatus()
    {
        if (!IsPlaying && _currentItem is null)
        {
            _announcements.Announce("Nothing is currently playing.");
            return;
        }

        var pos = PlexMediaItem.FormatTime((long)(PositionSeconds * 1000));
        var dur = PlexMediaItem.FormatTime((long)(DurationSeconds * 1000));
        var rem = PlexMediaItem.FormatTime((long)(Math.Max(0, DurationSeconds - PositionSeconds) * 1000));
        var codec = string.IsNullOrWhiteSpace(ActiveAudioCodec) ? "unknown" : ActiveAudioCodec.ToUpperInvariant();
        var excl = IsAudioExclusiveActive ? "exclusive passthrough" : "shared mode";
        var vol = IsMuted ? "muted" : $"volume {Volume:0}%";
        _announcements.Announce($"{(IsPaused ? "Paused" : "Playing")} at {pos} of {dur}, {rem} remaining. Audio codec {codec}, {excl}, {vol}.");
    }

    public async Task StopAsync()
    {
        _userStopped = true;
        _savedAidBeforePause = null;
        _audioReleasedForPause = false;
        var item = _currentItem;
        await ReportTimelineNowAsync("stopped");
        await ShutdownMpvAsync();
        _earconService.Play(EarconCue.PlaybackStop);
        _announcements.Announce("Playback stopped");
        _currentItem = null;
        _currentServer = null;
        ActiveMarker = null;
        StateChanged?.Invoke();
        PlaybackEnded?.Invoke(item, false);
    }

    private void OnPropertyChanged(string prop, JsonNode? data)
    {
        switch (prop)
        {
            case "time-pos":
                if (data is JsonValue tv && tv.TryGetValue<double>(out var t))
                {
                    PositionSeconds = t;
                    CheckMarkers(t);
                    if ((DateTime.UtcNow - _lastTimelineReportUtc).TotalSeconds >= 10)
                    {
                        _lastTimelineReportUtc = DateTime.UtcNow;
                        _ = ReportTimelineNowAsync(IsPaused ? "paused" : "playing");
                    }
                    StateChanged?.Invoke();
                }
                break;

            case "duration":
                if (data is JsonValue dv && dv.TryGetValue<double>(out var d))
                {
                    DurationSeconds = d;
                    StateChanged?.Invoke();
                }
                break;

            case "pause":
                if (data is JsonValue pv && pv.TryGetValue<bool>(out var p))
                {
                    if (p != IsPaused)
                    {
                        IsPaused = p;
                        _ = HandlePauseAudioReleaseAsync(p);
                        _ = ReportTimelineNowAsync(p ? "paused" : "playing");
                    }
                    StateChanged?.Invoke();
                }
                break;

            case "audio-codec-name":
                ActiveAudioCodec = data?.GetValue<string>() ?? string.Empty;
                StateChanged?.Invoke();
                break;

            case "fullscreen":
                if (data is JsonValue fv && fv.TryGetValue<bool>(out var f))
                {
                    IsFullscreen = f;
                    StateChanged?.Invoke();
                }
                break;

            case "volume":
                if (data is JsonValue vv && vv.TryGetValue<double>(out var v))
                {
                    var rounded = ClampVolume(v);
                    var changed = Math.Abs(rounded - Volume) >= 0.5;
                    Volume = rounded;
                    if (_ignoreNextVolumeEvent)
                    {
                        _ignoreNextVolumeEvent = false;
                    }
                    else if (_initialVolumeObserved && changed)
                    {
                        AnnounceVolumeChange(rounded);
                    }
                    _initialVolumeObserved = true;
                    StateChanged?.Invoke();
                }
                break;

            case "mute":
                if (data is JsonValue mv && mv.TryGetValue<bool>(out var m))
                {
                    var changed = m != IsMuted;
                    IsMuted = m;
                    if (_ignoreNextMuteEvent)
                    {
                        _ignoreNextMuteEvent = false;
                    }
                    else if (changed)
                    {
                        _earconService.Play(m ? EarconCue.ToggleOff : EarconCue.ToggleOn);
                        _announcements.Announce(m ? "Muted" : "Unmuted");
                    }
                    StateChanged?.Invoke();
                }
                break;

            case "audio-out-params/format":
                var fmt = data?.GetValue<string>() ?? string.Empty;
                IsBitstreaming = fmt.StartsWith("spdif", StringComparison.OrdinalIgnoreCase);
                StateChanged?.Invoke();
                break;

            case "sub-text":
                var sub = data?.GetValue<string>() ?? string.Empty;
                DialogueActiveSinceUtc = string.IsNullOrWhiteSpace(sub) ? null : DateTime.UtcNow;
                break;
        }
    }

    private void CheckMarkers(double positionSec)
    {
        if (_currentItem is null || _currentItem.Markers.Count == 0)
        {
            ActiveMarker = null;
            return;
        }

        var posMs = (long)(positionSec * 1000);
        var match = _currentItem.Markers.FirstOrDefault(m =>
            posMs >= m.StartTimeOffsetMs && posMs < m.EndTimeOffsetMs - 1000);
        ActiveMarker = match;

        if (match is not null)
        {
            var key = $"{_currentItem.RatingKey}:{match.Type}:{match.StartTimeOffsetMs}";
            if (_lastAnnouncedMarkerKey != key)
            {
                _lastAnnouncedMarkerKey = key;
                if (_settingsService.Current.AutoSkipIntro && match.Type == "intro")
                {
                    _ = SeekAbsoluteAsync(match.EndTimeOffsetMs / 1000.0);
                    _announcements.Announce("Auto-skipped intro");
                }
                else
                {
                    _announcements.Announce($"{match.Label} available. Press Shift+I.", EarconCue.SkipMarkerAvailable);
                }
            }
        }
    }

    private void OnEndOfFile(string reason)
    {
        if (_userStopped || _currentItem is null) return;
        if (reason == "eof")
        {
            var endedItem = _currentItem;
            _ = ReportTimelineNowAsync("stopped");
            _currentItem = null;
            ActiveMarker = null;
            StateChanged?.Invoke();
            PlaybackEnded?.Invoke(endedItem, true);
        }
    }

    private void OnDisconnected()
    {
        if (!_userStopped && _currentItem is not null)
        {
            var item = _currentItem;
            _currentItem = null;
            ActiveMarker = null;
            StateChanged?.Invoke();
            PlaybackEnded?.Invoke(item, false);
        }
    }

    private Task ReportTimelineNowAsync(string state)
    {
        if (_currentServer is null || _currentItem is null)
        {
            return Task.CompletedTask;
        }
        return _timelineService.ReportAsync(
            _currentServer,
            _currentItem,
            state,
            (long)(PositionSeconds * 1000),
            (long)(DurationSeconds * 1000));
    }

    private async Task ShutdownMpvAsync()
    {
        if (_ipc is not null)
        {
            try { await _ipc.SendCommandAsync(["quit"]); } catch { }
            await _ipc.DisposeAsync();
            _ipc = null;
        }
        if (_process is not null)
        {
            try
            {
                if (!_process.HasExited)
                {
                    await Task.Run(() => _process.WaitForExit(1000));
                }
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                }
            }
            catch { }
            _process.Dispose();
            _process = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await ShutdownMpvAsync();
        _pauseReleaseLock.Dispose();
    }
}
