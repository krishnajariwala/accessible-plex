using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;

namespace AccessiblePlex.Services.Updates;

public sealed record UpdateInfo(
    Version Version,
    string TagName,
    string ReleaseNotes,
    string ReleasePageUrl,
    string DownloadUrl,
    string AssetFileName,
    string? Sha256SumsUrl,
    bool IsAppOnlyUpdate);

public sealed class AppUpdateService
{
    private readonly HttpClient _httpClient;
    private readonly SettingsService _settingsService;

    public AppUpdateService(HttpClient httpClient, SettingsService settingsService)
    {
        _httpClient = httpClient;
        _settingsService = settingsService;
    }

    public static Version GetCurrentVersion()
    {
        var raw = Assembly.GetExecutingAssembly().GetName().Version;
        if (raw is null) return new Version(1, 0, 0);
        return new Version(raw.Major, raw.Minor, Math.Max(0, raw.Build));
    }

    public async Task<UpdateInfo?> CheckForUpdateAsync(CancellationToken ct = default)
    {
        var repo = (_settingsService.Current.UpdateRepository ?? string.Empty).Trim().Trim('/');
        if (string.IsNullOrWhiteSpace(repo) || !repo.Contains('/'))
        {
            return null;
        }

        var url = $"https://api.github.com/repos/{repo}/releases/latest";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");
        req.Headers.TryAddWithoutValidation("User-Agent", $"AccessiblePlex/{GetCurrentVersion()}");

        using var resp = await _httpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            return null;
        }

        var json = await resp.Content.ReadAsStringAsync(ct);
        return ParseLatestReleaseJson(json, GetCurrentVersion());
    }

    public static UpdateInfo? ParseLatestReleaseJson(string json, Version currentVersion)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True) return null;
        if (root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True) return null;

        var tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? string.Empty : string.Empty;
        if (!TryParseVersion(tag, out var latestVersion))
        {
            return null;
        }

        if (!IsNewerVersion(latestVersion, currentVersion))
        {
            return null;
        }

        var body = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? string.Empty : string.Empty;
        var htmlUrl = root.TryGetProperty("html_url", out var htmlEl) ? htmlEl.GetString() ?? string.Empty : string.Empty;

        string? updateUrl = null;
        string? updateName = null;
        string? setupUrl = null;
        string? setupName = null;
        string? sumsUrl = null;

        if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
        {
            foreach (var asset in assets.EnumerateArray())
            {
                var name = asset.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? string.Empty : string.Empty;
                var dl = asset.TryGetProperty("browser_download_url", out var dEl) ? dEl.GetString() ?? string.Empty : string.Empty;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(dl)) continue;

                if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase))
                {
                    sumsUrl = dl;
                }
                else if (name.StartsWith("AccessiblePlex-Update-", StringComparison.OrdinalIgnoreCase) &&
                         name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    updateUrl = dl;
                    updateName = name;
                }
                else if (name.StartsWith("AccessiblePlex-Setup-", StringComparison.OrdinalIgnoreCase) &&
                         name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    setupUrl = dl;
                    setupName = name;
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(updateUrl) && !string.IsNullOrWhiteSpace(updateName))
        {
            return new UpdateInfo(latestVersion, tag, body, htmlUrl, updateUrl, updateName, sumsUrl, IsAppOnlyUpdate: true);
        }
        if (!string.IsNullOrWhiteSpace(setupUrl) && !string.IsNullOrWhiteSpace(setupName))
        {
            return new UpdateInfo(latestVersion, tag, body, htmlUrl, setupUrl, setupName, sumsUrl, IsAppOnlyUpdate: false);
        }

        return null;
    }

    public async Task<string> DownloadAndVerifyUpdateAsync(
        UpdateInfo update,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(update.Sha256SumsUrl))
        {
            throw new CryptographicException("Release is missing SHA256SUMS.txt — refusing to install unverified update.");
        }

        if (!update.DownloadUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            !update.Sha256SumsUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            throw new CryptographicException("Update URLs must use HTTPS.");
        }

        using var sumsReq = new HttpRequestMessage(HttpMethod.Get, update.Sha256SumsUrl);
        sumsReq.Headers.TryAddWithoutValidation("User-Agent", $"AccessiblePlex/{GetCurrentVersion()}");
        using var sumsResp = await _httpClient.SendAsync(sumsReq, ct);
        sumsResp.EnsureSuccessStatusCode();
        var sumsText = await sumsResp.Content.ReadAsStringAsync(ct);

        var expectedHash = ParseSha256Sums(sumsText, update.AssetFileName)
            ?? throw new CryptographicException($"Checksum for {update.AssetFileName} was not found in SHA256SUMS.txt.");

        var tempDir = Path.Combine(Path.GetTempPath(), "AccessiblePlexUpdate");
        Directory.CreateDirectory(tempDir);
        var targetPath = SettingsService.ResolveSafeDownloadPath(tempDir, update.AssetFileName);

        using var dlReq = new HttpRequestMessage(HttpMethod.Get, update.DownloadUrl);
        dlReq.Headers.TryAddWithoutValidation("User-Agent", $"AccessiblePlex/{GetCurrentVersion()}");
        using var dlResp = await _httpClient.SendAsync(dlReq, HttpCompletionOption.ResponseHeadersRead, ct);
        dlResp.EnsureSuccessStatusCode();

        var totalBytes = dlResp.Content.Headers.ContentLength ?? 1;
        await using (var src = await dlResp.Content.ReadAsStreamAsync(ct))
        await using (var dst = File.Create(targetPath))
        {
            var buf = new byte[128 * 1024];
            long readTotal = 0;
            int read;
            while ((read = await src.ReadAsync(buf, ct)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, read), ct);
                readTotal += read;
                progress?.Report(Math.Clamp((double)readTotal / totalBytes * 100.0, 0, 100));
            }
        }

        if (!VerifyFileSha256(targetPath, expectedHash))
        {
            try { File.Delete(targetPath); } catch { }
            throw new CryptographicException("Downloaded update failed SHA-256 verification and was deleted for safety.");
        }

        progress?.Report(100);
        return targetPath;
    }

    public static void LaunchVerifiedInstallerAndExit(string verifiedExePath)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = verifiedExePath,
            Arguments = "/SILENT /CLOSEAPPLICATIONS /RESTARTAPPLICATIONS",
            UseShellExecute = true
        });
        Application.Current?.Shutdown();
    }

    public static string? ParseSha256Sums(string content, string targetFileName)
    {
        if (string.IsNullOrWhiteSpace(content) || string.IsNullOrWhiteSpace(targetFileName)) return null;
        foreach (var rawLine in content.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = rawLine.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;
            var filePart = parts[^1].TrimStart('*');
            if (filePart.Equals(targetFileName, StringComparison.OrdinalIgnoreCase))
            {
                return parts[0].Trim();
            }
        }
        return null;
    }

    public static bool VerifyFileSha256(string filePath, string expectedHexHash)
    {
        if (!File.Exists(filePath) || string.IsNullOrWhiteSpace(expectedHexHash)) return false;
        using var stream = File.OpenRead(filePath);
        var hashBytes = SHA256.HashData(stream);
        var actualHex = Convert.ToHexString(hashBytes);
        return actualHex.Equals(expectedHexHash.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public static bool TryParseVersion(string tag, out Version version)
    {
        version = new Version(0, 0, 0);
        var clean = tag.Trim().TrimStart('v', 'V');
        var dashIdx = clean.IndexOf('-');
        if (dashIdx > 0) clean = clean[..dashIdx];
        if (!Version.TryParse(clean, out var parsed) || parsed is null) return false;
        version = new Version(parsed.Major, parsed.Minor, Math.Max(0, parsed.Build));
        return true;
    }

    public static bool IsNewerVersion(Version candidate, Version current)
    {
        var c = new Version(candidate.Major, candidate.Minor, Math.Max(0, candidate.Build));
        var cur = new Version(current.Major, current.Minor, Math.Max(0, current.Build));
        return c > cur;
    }
}
