using System.IO;
using System.Net.Http;
using AccessiblePlex.Models;

namespace AccessiblePlex.Services.Plex;

public sealed class PlexTimelineService
{
    private readonly HttpClient _httpClient;
    private readonly SettingsService _settingsService;

    public PlexTimelineService(HttpClient httpClient, SettingsService settingsService)
    {
        _httpClient = httpClient;
        _settingsService = settingsService;
    }

    public static string BuildTimelineUrl(
        PlexServer server,
        string ratingKey,
        string state,
        long timeMs,
        long durationMs)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(server.BestUri);
        var safeState = state switch
        {
            "playing" or "paused" or "stopped" => state,
            _ => "stopped"
        };
        var key = Uri.EscapeDataString($"/library/metadata/{ratingKey}");
        var rk = Uri.EscapeDataString(ratingKey);
        return $"{server.BestUri.TrimEnd('/')}/:/timeline" +
               $"?ratingKey={rk}&key={key}&identifier=com.plexapp.plugins.library" +
               $"&state={safeState}&time={Math.Max(0, timeMs)}&duration={Math.Max(0, durationMs)}";
    }

    public async Task ReportAsync(
        PlexServer server,
        PlexMediaItem item,
        string state,
        long timeMs,
        long durationMs,
        CancellationToken ct = default)
    {
        if (!server.IsReachable || string.IsNullOrWhiteSpace(item.RatingKey))
        {
            return;
        }

        try
        {
            var url = BuildTimelineUrl(server, item.RatingKey, state, timeMs, durationMs);
            using var req = PlexHttpClientFactory.CreateRequest(
                HttpMethod.Get,
                url,
                _settingsService.Current.ClientIdentifier,
                server.AccessToken);
            using var resp = await _httpClient.SendAsync(req, ct);
            _ = resp.IsSuccessStatusCode;
        }
        catch
        {
            // Non-fatal: keep playback smooth if server timeline report fails transiently.
        }
    }

    public async Task<string> DownloadMediaFileAsync(
        PlexServer server,
        PlexMediaItem item,
        PlexPart part,
        string targetDirectory,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(targetDirectory);
        var ext = Path.GetExtension(part.File);
        if (string.IsNullOrWhiteSpace(ext))
        {
            ext = string.IsNullOrWhiteSpace(part.Container) ? ".mkv" : "." + part.Container.TrimStart('.');
        }
        var baseName = SettingsService.SanitizeFileName($"{item.DisplayTitle} [{server.Name}]{ext}");
        var safePath = SettingsService.ResolveSafeDownloadPath(targetDirectory, baseName);

        var url = PlexLibraryService.BuildDirectPlayUrl(server, part);
        using var req = PlexHttpClientFactory.CreateRequest(
            HttpMethod.Get,
            url,
            _settingsService.Current.ClientIdentifier,
            server.AccessToken);

        using var resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();

        var totalBytes = resp.Content.Headers.ContentLength ?? part.SizeBytes;
        await using var source = await resp.Content.ReadAsStreamAsync(ct);
        await using var destination = File.Create(safePath);

        var buffer = new byte[128 * 1024];
        long totalRead = 0;
        int read;
        while ((read = await source.ReadAsync(buffer, ct)) > 0)
        {
            await destination.WriteAsync(buffer.AsMemory(0, read), ct);
            totalRead += read;
            if (totalBytes > 0)
            {
                progress?.Report(Math.Clamp((double)totalRead / totalBytes * 100.0, 0.0, 100.0));
            }
        }

        progress?.Report(100.0);
        return safePath;
    }
}
