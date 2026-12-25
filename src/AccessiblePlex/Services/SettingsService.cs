using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using AccessiblePlex.Models;

namespace AccessiblePlex.Services;

public sealed partial class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly string _settingsPath;

    public SettingsService(string? customDirectory = null)
    {
        var dir = customDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "AccessiblePlex");
        _settingsPath = Path.Combine(dir, "settings.json");
        Current = Load();
    }

    public AppSettings Current { get; private set; }
    public string SettingsPath => _settingsPath;

    public AppSettings Load()
    {
        if (!File.Exists(_settingsPath))
        {
            var fresh = new AppSettings();
            Save(fresh);
            return fresh;
        }

        try
        {
            var json = File.ReadAllText(_settingsPath);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (loaded is null)
            {
                return new AppSettings();
            }

            if (string.IsNullOrWhiteSpace(loaded.ClientIdentifier))
            {
                loaded.ClientIdentifier = Guid.NewGuid().ToString("D");
            }
            if (string.IsNullOrWhiteSpace(loaded.DownloadsFolder))
            {
                loaded.DownloadsFolder = AppSettings.DefaultDownloadsFolder();
            }
            loaded.EarconVolume = Math.Clamp(loaded.EarconVolume, 0.0, 1.0);
            loaded.SpeechRate = Math.Clamp(loaded.SpeechRate, -10, 10);
            loaded.SpeechVolume = Math.Clamp(loaded.SpeechVolume, 0, 100);
            loaded.UiScalePercent = NormalizeUiScale(loaded.UiScalePercent);
            return loaded;
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return new AppSettings();
        }
    }

    public static int NormalizeUiScale(int percent) => percent switch
    {
        <= 112 => 100,
        <= 137 => 125,
        _ => 150
    };

    public void Save(AppSettings? settings = null)
    {
        if (settings is not null)
        {
            Current = settings;
        }

        var dir = Path.GetDirectoryName(_settingsPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(Current, JsonOptions);
        File.WriteAllText(_settingsPath, json);
    }

    public static string SanitizeFileName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "media_file";
        }

        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
        cleaned = cleaned.Replace("..", "_").Trim().Trim('.');
        cleaned = WhitespaceRegex().Replace(cleaned, " ");
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return "media_file";
        }
        return cleaned.Length > 180 ? cleaned[..180].Trim() : cleaned;
    }

    public static string ResolveSafeDownloadPath(string rootDir, string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDir);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);

        var fullRoot = Path.GetFullPath(rootDir);
        if (!fullRoot.EndsWith(Path.DirectorySeparatorChar))
        {
            fullRoot += Path.DirectorySeparatorChar;
        }

        var sanitized = SanitizeFileName(Path.GetFileName(fileName));
        if (fileName.Contains("..", StringComparison.Ordinal) ||
            Path.IsPathRooted(fileName) ||
            fileName.Contains('/', StringComparison.Ordinal) ||
            fileName.Contains('\\', StringComparison.Ordinal))
        {
            // Keep strictly the leaf sanitized filename and verify containment below.
            sanitized = SanitizeFileName(Path.GetFileName(fileName));
        }

        var candidate = Path.GetFullPath(Path.Combine(fullRoot, sanitized));
        if (!candidate.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Resolved download path escapes the configured downloads directory.");
        }

        return candidate;
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
