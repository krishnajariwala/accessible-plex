using System.Text.Json.Serialization;

namespace AccessiblePlex.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum SoundRoutingMode
{
    LeaveAsIs,
    ReleaseOnPause,
    SeparateSoundCard
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LibraryViewMode
{
    PosterGrid,
    CompactList
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AudioDescriptionOutputMode
{
    PreserveAtmosSeparateDevice,
    MixIntoMovieAudio
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AiDescriptionProvider
{
    BuiltInLocal,
    GoogleGemini,
    AnthropicClaude,
    OpenAiGpt
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AdVoiceEngine
{
    PiperNeural,
    WindowsSapi
}

public sealed class AppSettings
{
    public string ClientIdentifier { get; set; } = Guid.NewGuid().ToString("D");

    public SoundRoutingMode SoundMode { get; set; } = SoundRoutingMode.ReleaseOnPause;

    public string MovieAudioDeviceId { get; set; } = "auto";
    public string MovieAudioDeviceName { get; set; } = "System Default (Auto)";

    public string SpeechSoundCardId { get; set; } = string.Empty;
    public string SpeechSoundCardName { get; set; } = "Windows Default";

    public bool EnableDirectSpeechOnSoundCard { get; set; } = true;
    public int SpeechRate { get; set; } = 1;
    public int SpeechVolume { get; set; } = 90;

    public bool EnableEarcons { get; set; } = true;
    public double EarconVolume { get; set; } = 0.35;

    public bool EnableAudioPassthrough { get; set; } = true;
    public bool EnableWasapiExclusive { get; set; } = true;
    public bool EnableHdrPassthrough { get; set; } = true;
    public bool EnableHardwareDecoding { get; set; } = true;

    public bool AutoSkipIntro { get; set; } = false;
    public bool AutoPlayNextEpisode { get; set; } = true;
    public bool AllowInsecureLanHttpFallback { get; set; } = false;

    // Audio Description & AI Settings
    public bool PreferAudioDescriptionByDefault { get; set; } = false;
    public bool AnnounceAudioDescriptionWhileBrowsing { get; set; } = true;
    public AudioDescriptionOutputMode AdOutputMode { get; set; } = AudioDescriptionOutputMode.PreserveAtmosSeparateDevice;
    public AdVoiceEngine AdVoiceEngine { get; set; } = AdVoiceEngine.PiperNeural;
    public double AdSpeechVolume { get; set; } = 0.95;
    public double AdSpeechSpeed { get; set; } = 1.0;
    public int DuckMovieVolumePercent { get; set; } = 42;
    public bool EnableContinuousAiAd { get; set; } = false;
    public int AiAdIntervalSeconds { get; set; } = 7;
    public bool AutoPauseOnDescribeScene { get; set; } = false;
    public AiDescriptionProvider AiProvider { get; set; } = AiDescriptionProvider.BuiltInLocal;
    public string LocalAiModelPreset { get; set; } = "SmolVLM2-500M";
    public string GeminiModel { get; set; } = "gemini-2.5-flash";
    public string ClaudeModel { get; set; } = "claude-sonnet-4-20250514";
    public string OpenAiModel { get; set; } = "gpt-4o-mini";
    public string ExternalAdFolder { get; set; } = string.Empty;

    public LibraryViewMode ViewMode { get; set; } = LibraryViewMode.PosterGrid;
    public int UiScalePercent { get; set; } = 100;
    public string DownloadsFolder { get; set; } = DefaultDownloadsFolder();
    public string MpvPath { get; set; } = string.Empty;
    public bool HasCompletedSetup { get; set; } = false;

    // Auto-Updater (GitHub Releases with SHA-256 verification)
    public bool AutoCheckForUpdates { get; set; } = true;
    public string UpdateRepository { get; set; } = "krishnajariwala/accessible-plex";
    public string SkippedUpdateVersion { get; set; } = string.Empty;

    public static string DefaultDownloadsFolder()
    {
        var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
        if (string.IsNullOrWhiteSpace(videos))
        {
            videos = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }
        return System.IO.Path.Combine(videos, "AccessiblePlexDownloads");
    }
}

public sealed class StoredCredentials
{
    public string AuthToken { get; set; } = string.Empty;
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string UserId { get; set; } = string.Empty;
    public string HomeUserUuid { get; set; } = string.Empty;
    public bool HomePinProtected { get; set; } = false;

    // Optional cloud AI vision keys (encrypted at rest via Windows DPAPI)
    public string GeminiApiKey { get; set; } = string.Empty;
    public string ClaudeApiKey { get; set; } = string.Empty;
    public string OpenAiApiKey { get; set; } = string.Empty;
}
