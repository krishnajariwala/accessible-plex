using System.Net.Http;
using System.Text;
using System.Text.Json;
using AccessiblePlex.Models;

namespace AccessiblePlex.Services.Plex;

public sealed class PlexInviteService
{
    private readonly HttpClient _httpClient;
    private readonly SettingsService _settingsService;

    public PlexInviteService(HttpClient httpClient, SettingsService settingsService)
    {
        _httpClient = httpClient;
        _settingsService = settingsService;
    }

    public async Task<IReadOnlyList<PlexPendingInvite>> GetReceivedPendingInvitesAsync(
        string accountToken,
        CancellationToken ct = default)
    {
        var json = await SendGetAsync(
            "https://clients.plex.tv/api/v2/shared_servers/invites/received/pending",
            accountToken,
            ct);
        return json is null ? [] : ParsePendingInvitesJson(json, isReceived: true);
    }

    public async Task<IReadOnlyList<PlexPendingInvite>> GetOwnedPendingInvitesAsync(
        string accountToken,
        CancellationToken ct = default)
    {
        var json = await SendGetAsync(
            "https://plex.tv/api/v2/shared_servers/invites/owned/pending",
            accountToken,
            ct);
        return json is null ? [] : ParsePendingInvitesJson(json, isReceived: false);
    }

    public async Task<IReadOnlyList<PlexAcceptedShare>> GetAcceptedReceivedSharesAsync(
        string accountToken,
        CancellationToken ct = default)
    {
        var json = await SendGetAsync(
            "https://clients.plex.tv/api/v2/shared_servers/received/accepted",
            accountToken,
            ct);
        return json is null ? [] : ParseAcceptedSharesJson(json, owned: false);
    }

    public async Task<IReadOnlyList<PlexAcceptedShare>> GetAcceptedOwnedSharesAsync(
        string accountToken,
        CancellationToken ct = default)
    {
        var json = await SendGetAsync(
            "https://clients.plex.tv/api/v2/shared_servers/owned/accepted",
            accountToken,
            ct);
        return json is null ? [] : ParseAcceptedSharesJson(json, owned: true);
    }

    public async Task<bool> AcceptInviteAsync(
        string accountToken,
        long sharedServerId,
        CancellationToken ct = default)
    {
        var clientId = _settingsService.Current.ClientIdentifier;
        var url = $"https://clients.plex.tv/api/v2/shared_servers/{sharedServerId}/accept";
        using var req = PlexHttpClientFactory.CreateRequest(HttpMethod.Post, url, clientId, accountToken);
        using var resp = await _httpClient.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<bool> DeclineOrCancelInviteAsync(
        string accountToken,
        long sharedServerId,
        CancellationToken ct = default)
    {
        var clientId = _settingsService.Current.ClientIdentifier;
        var url = $"https://clients.plex.tv/api/v2/shared_servers/{sharedServerId}";
        using var req = PlexHttpClientFactory.CreateRequest(HttpMethod.Delete, url, clientId, accountToken);
        using var resp = await _httpClient.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<(bool Success, string Message)> SendServerInviteAsync(
        string accountToken,
        string machineIdentifier,
        string invitedEmail,
        IReadOnlyList<int> librarySectionIds,
        bool allowSync,
        bool allowTuners,
        CancellationToken ct = default)
    {
        var clientId = _settingsService.Current.ClientIdentifier;
        var payload = BuildSendInvitePayloadJson(
            machineIdentifier,
            invitedEmail,
            librarySectionIds,
            allowSync,
            allowTuners);

        using var req = PlexHttpClientFactory.CreateRequest(
            HttpMethod.Post,
            "https://plex.tv/api/v2/shared_servers",
            clientId,
            accountToken);
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct);
        if (resp.IsSuccessStatusCode)
        {
            return (true, $"Invite sent to {invitedEmail}.");
        }

        var body = await resp.Content.ReadAsStringAsync(ct);
        var errorMsg = TryExtractErrorMessage(body);
        return (false, string.IsNullOrWhiteSpace(errorMsg)
            ? $"Invite failed (HTTP {(int)resp.StatusCode})."
            : errorMsg);
    }

    public static string BuildSendInvitePayloadJson(
        string machineIdentifier,
        string invitedEmail,
        IReadOnlyList<int> librarySectionIds,
        bool allowSync,
        bool allowTuners)
    {
        var body = new
        {
            machineIdentifier,
            invitedEmail = invitedEmail.Trim(),
            librarySectionIds,
            settings = new
            {
                allowSync = allowSync ? 1 : 0,
                allowTuners = allowTuners ? 1 : 0
            }
        };
        return JsonSerializer.Serialize(body);
    }

    public static List<PlexPendingInvite> ParsePendingInvitesJson(string json, bool isReceived)
    {
        var result = new List<PlexPendingInvite>();
        if (string.IsNullOrWhiteSpace(json)) return result;

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var entry in doc.RootElement.EnumerateArray())
        {
            var ownerName = ExtractUserDisplayName(entry, "owner");
            var invitedName = ExtractUserDisplayName(entry, "invited");
            var friendshipStatus = GetString(entry, "friendshipStatus");

            if (entry.TryGetProperty("sharedServers", out var serversArr) &&
                serversArr.ValueKind == JsonValueKind.Array &&
                serversArr.GetArrayLength() > 0)
            {
                foreach (var srv in serversArr.EnumerateArray())
                {
                    var id = GetLong(srv, "id");
                    if (id <= 0) continue;

                    var fallbackInvited = GetString(srv, "invitedEmail");
                    result.Add(new PlexPendingInvite
                    {
                        SharedServerId = id,
                        ServerName = FirstNonEmpty(GetString(srv, "name"), "Unnamed Server"),
                        MachineIdentifier = GetString(srv, "machineIdentifier"),
                        OwnerName = FirstNonEmpty(ownerName, "Unknown"),
                        InvitedName = FirstNonEmpty(invitedName, fallbackInvited, "Unknown"),
                        FriendshipStatus = friendshipStatus,
                        IsReceived = isReceived
                    });
                }
            }
            else
            {
                var id = GetLong(entry, "id");
                if (id > 0)
                {
                    var srvName = FirstNonEmpty(GetString(entry, "name"), "Unnamed Server");
                    var fallbackInvited = GetString(entry, "invitedEmail");
                    result.Add(new PlexPendingInvite
                    {
                        SharedServerId = id,
                        ServerName = srvName,
                        MachineIdentifier = GetString(entry, "machineIdentifier"),
                        OwnerName = FirstNonEmpty(ownerName, "Unknown"),
                        InvitedName = FirstNonEmpty(invitedName, fallbackInvited, "Unknown"),
                        FriendshipStatus = friendshipStatus,
                        IsReceived = isReceived
                    });
                }
            }
        }

        return result;
    }

    public static List<PlexAcceptedShare> ParseAcceptedSharesJson(string json, bool owned)
    {
        var result = new List<PlexAcceptedShare>();
        if (string.IsNullOrWhiteSpace(json)) return result;

        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var entry in doc.RootElement.EnumerateArray())
        {
            var id = GetLong(entry, "id");
            if (id <= 0) continue;

            var partner = owned
                ? FirstNonEmpty(ExtractUserDisplayName(entry, "invited"), GetString(entry, "invitedEmail"), "Unknown")
                : FirstNonEmpty(ExtractUserDisplayName(entry, "owner"), GetString(entry, "sourceTitle"), "Unknown");

            result.Add(new PlexAcceptedShare
            {
                SharedServerId = id,
                ServerName = FirstNonEmpty(GetString(entry, "name"), "Unnamed Server"),
                MachineIdentifier = GetString(entry, "machineIdentifier"),
                PartnerName = partner,
                Owned = owned
            });
        }

        return result;
    }

    private async Task<string?> SendGetAsync(string url, string accountToken, CancellationToken ct)
    {
        var clientId = _settingsService.Current.ClientIdentifier;
        using var req = PlexHttpClientFactory.CreateRequest(HttpMethod.Get, url, clientId, accountToken);
        using var resp = await _httpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
        {
            return null;
        }
        return await resp.Content.ReadAsStringAsync(ct);
    }

    private static string ExtractUserDisplayName(JsonElement parent, string prop)
    {
        if (!parent.TryGetProperty(prop, out var obj) || obj.ValueKind != JsonValueKind.Object)
        {
            return string.Empty;
        }
        return FirstNonEmpty(
            GetString(obj, "friendlyName"),
            GetString(obj, "title"),
            GetString(obj, "username"),
            GetString(obj, "email"));
    }

    private static string TryExtractErrorMessage(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("errors", out var errs) &&
                errs.ValueKind == JsonValueKind.Array &&
                errs.GetArrayLength() > 0)
            {
                return GetString(errs[0], "message");
            }
        }
        catch (JsonException) { }
        return string.Empty;
    }

    private static string GetString(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;

    private static long GetLong(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.TryGetInt64(out var l) ? l : 0;

    private static string FirstNonEmpty(params string[] values)
        => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? string.Empty;
}
