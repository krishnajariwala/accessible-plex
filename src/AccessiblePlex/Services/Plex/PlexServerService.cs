using System.Net.Http;
using System.Text.Json;
using AccessiblePlex.Models;

namespace AccessiblePlex.Services.Plex;

public sealed class PlexServerService
{
    private readonly HttpClient _httpClient;
    private readonly SettingsService _settingsService;

    public PlexServerService(HttpClient httpClient, SettingsService settingsService)
    {
        _httpClient = httpClient;
        _settingsService = settingsService;
    }

    public async Task<IReadOnlyList<PlexServer>> DiscoverServersAsync(
        string accountToken,
        bool allowInsecureLanHttp,
        CancellationToken ct = default)
    {
        var clientId = _settingsService.Current.ClientIdentifier;
        using var request = PlexHttpClientFactory.CreateRequest(
            HttpMethod.Get,
            "https://plex.tv/api/v2/resources?includeHttps=1&includeIPv6=1&includeRelay=1",
            clientId,
            accountToken);

        using var response = await _httpClient.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync(ct);
        var servers = ParseResourcesJson(json);

        // Probe best reachable URI for each server in parallel.
        await Task.WhenAll(servers.Select(async server =>
        {
            server.BestUri = await FindBestConnectionUriAsync(server, allowInsecureLanHttp, ct);
        }));

        return servers
            .OrderByDescending(s => s.IsReachable)
            .ThenByDescending(s => s.Owned)
            .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static List<PlexServer> ParseResourcesJson(string json)
    {
        var result = new List<PlexServer>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var el in doc.RootElement.EnumerateArray())
        {
            var provides = GetString(el, "provides");
            if (!provides.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                         .Contains("server", StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            var connections = new List<PlexConnection>();
            if (el.TryGetProperty("connections", out var connArr) && connArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var c in connArr.EnumerateArray())
                {
                    var uri = GetString(c, "uri").TrimEnd('/');
                    if (string.IsNullOrWhiteSpace(uri)) continue;
                    connections.Add(new PlexConnection
                    {
                        Protocol = GetString(c, "protocol"),
                        Address = GetString(c, "address"),
                        Port = c.TryGetProperty("port", out var p) && p.TryGetInt32(out var port) ? port : 32400,
                        Uri = uri,
                        Local = GetBool(c, "local"),
                        Relay = GetBool(c, "relay"),
                        IPv6 = GetBool(c, "IPv6")
                    });
                }
            }

            DateTimeOffset? lastSeen = null;
            var lastSeenRaw = GetString(el, "lastSeenAt");
            if (!string.IsNullOrWhiteSpace(lastSeenRaw) &&
                DateTimeOffset.TryParse(lastSeenRaw, out var parsedLastSeen))
            {
                lastSeen = parsedLastSeen;
            }

            result.Add(new PlexServer
            {
                Name = GetString(el, "name"),
                ClientIdentifier = GetString(el, "clientIdentifier"),
                AccessToken = GetString(el, "accessToken"),
                SourceTitle = GetString(el, "sourceTitle"),
                LastSeenAt = lastSeen,
                Owned = GetBool(el, "owned"),
                Home = GetBool(el, "home"),
                Presence = GetBool(el, "presence"),
                Connections = connections
            });
        }

        return result;
    }

    public static IReadOnlyList<PlexConnection> PrioritizeConnections(
        IEnumerable<PlexConnection> connections,
        bool allowInsecureLanHttp)
    {
        return connections
            .Where(c =>
            {
                if (c.Protocol.Equals("https", StringComparison.OrdinalIgnoreCase) ||
                    c.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                // Only allow plain HTTP on local LAN if user explicitly opted in.
                return allowInsecureLanHttp && c.Local && !c.Relay;
            })
            .OrderBy(c =>
            {
                var isHttps = c.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
                if (isHttps && c.Local && !c.Relay) return 0;   // Direct LAN HTTPS
                if (isHttps && !c.Local && !c.Relay) return 1;  // Direct Remote HTTPS
                if (isHttps && c.Relay) return 2;               // Plex Relay HTTPS
                return 3;                                       // Opt-in LAN HTTP fallback
            })
            .ThenBy(c => c.IPv6 ? 1 : 0)
            .ToList();
    }

    private async Task<string?> FindBestConnectionUriAsync(
        PlexServer server,
        bool allowInsecureLanHttp,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(server.AccessToken))
        {
            return null;
        }

        var candidates = PrioritizeConnections(server.Connections, allowInsecureLanHttp);
        if (candidates.Count == 0)
        {
            return null;
        }

        var clientId = _settingsService.Current.ClientIdentifier;
        using var probeClient = PlexHttpClientFactory.CreateClient(TimeSpan.FromSeconds(8));

        // Probe candidates concurrently and return the highest-priority reachable one.
        var tasks = candidates.Select(async conn =>
        {
            try
            {
                using var req = PlexHttpClientFactory.CreateRequest(
                    HttpMethod.Get,
                    $"{conn.Uri}/library/sections",
                    clientId,
                    server.AccessToken);
                using var resp = await probeClient.SendAsync(req, ct);
                return resp.IsSuccessStatusCode ? conn.Uri : null;
            }
            catch
            {
                return null;
            }
        }).ToList();

        var results = await Task.WhenAll(tasks);
        return results.FirstOrDefault(u => !string.IsNullOrWhiteSpace(u));
    }

    private static string GetString(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;

    private static bool GetBool(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.True;
}
