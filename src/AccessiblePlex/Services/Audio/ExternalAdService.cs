using System.IO;
using System.Text.RegularExpressions;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace AccessiblePlex.Services.Audio;

public sealed record AdScriptCue(double StartSeconds, double EndSeconds, string Text);

public sealed partial class ExternalAdService : IDisposable
{
    private MediaFoundationReader? _reader;
    private WasapiOut? _output;
    private readonly object _lock = new();

    public string? LoadedFilePath { get; private set; }
    public bool IsAudioTrackLoaded => _reader is not null;
    public List<AdScriptCue> ScriptCues { get; private set; } = [];
    public double SyncOffsetMs { get; set; }

    public void LoadExternalAudio(string filePath, string? targetDeviceId, float volume = 0.95f)
    {
        Unload();
        lock (_lock)
        {
            _reader = new MediaFoundationReader(filePath);
            _output = EarconService.CreateWasapiOutput(targetDeviceId);
            _output.Init(_reader);
            _output.Volume = Math.Clamp(volume, 0f, 1f);
            LoadedFilePath = filePath;
        }
    }

    public void LoadScriptFile(string filePath)
    {
        Unload();
        var content = File.ReadAllText(filePath);
        ScriptCues = ParseScript(content);
        LoadedFilePath = filePath;
    }

    public void SyncToPlayback(double positionSeconds, bool isPaused)
    {
        lock (_lock)
        {
            if (_reader is null || _output is null) return;
            var target = TimeSpan.FromSeconds(Math.Max(0, positionSeconds + SyncOffsetMs / 1000.0));
            if (target < _reader.TotalTime)
            {
                if (Math.Abs((_reader.CurrentTime - target).TotalSeconds) > 0.6)
                {
                    _reader.CurrentTime = target;
                }
            }

            if (isPaused && _output.PlaybackState == PlaybackState.Playing)
            {
                _output.Pause();
            }
            else if (!isPaused && _output.PlaybackState != PlaybackState.Playing && target < _reader.TotalTime)
            {
                _output.Play();
            }
        }
    }

    public void Unload()
    {
        lock (_lock)
        {
            _output?.Stop();
            _output?.Dispose();
            _output = null;
            _reader?.Dispose();
            _reader = null;
            ScriptCues = [];
            LoadedFilePath = null;
        }
    }

    public static List<AdScriptCue> ParseScript(string content)
    {
        var cues = new List<AdScriptCue>();
        if (string.IsNullOrWhiteSpace(content)) return cues;

        var normalized = content.Replace("\r\n", "\n").Replace('\r', '\n');
        var blocks = Regex.Split(normalized, @"\n{2,}");

        foreach (var block in blocks)
        {
            var lines = block.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var timeLineIdx = Array.FindIndex(lines, l => TimestampLineRegex().IsMatch(l));
            if (timeLineIdx < 0) continue;

            var match = TimestampLineRegex().Match(lines[timeLineIdx]);
            if (!match.Success) continue;

            var startSec = ParseTimestamp(match.Groups[1].Value);
            var endSec = ParseTimestamp(match.Groups[2].Value);
            var text = string.Join(" ", lines.Skip(timeLineIdx + 1))
                .Replace("<i>", "").Replace("</i>", "")
                .Replace("<b>", "").Replace("</b>", "").Trim();
            text = HtmlTagRegex().Replace(text, "").Trim();

            if (!string.IsNullOrWhiteSpace(text))
            {
                cues.Add(new AdScriptCue(startSec, Math.Max(startSec, endSec), text));
            }
        }

        return cues.OrderBy(c => c.StartSeconds).ToList();
    }

    private static double ParseTimestamp(string raw)
    {
        var clean = raw.Trim().Replace(',', '.');
        var parts = clean.Split(':');
        if (parts.Length == 3 &&
            double.TryParse(parts[0], out var h) &&
            double.TryParse(parts[1], out var m) &&
            double.TryParse(parts[2], System.Globalization.CultureInfo.InvariantCulture, out var s))
        {
            return h * 3600 + m * 60 + s;
        }
        if (parts.Length == 2 &&
            double.TryParse(parts[0], out var mm) &&
            double.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out var ss))
        {
            return mm * 60 + ss;
        }
        return 0;
    }

    public void Dispose() => Unload();

    [GeneratedRegex(@"((?:\d{1,2}:)?\d{2}:\d{2}[.,]\d{3})\s*-->\s*((?:\d{1,2}:)?\d{2}:\d{2}[.,]\d{3})")]
    private static partial Regex TimestampLineRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex HtmlTagRegex();
}
