using System.Net.Http;
using System.Text.Json;
using AccessiblePlex.Models;

namespace AccessiblePlex.Services.Plex;

public sealed class PlexAuthService
{
    private readonly HttpClient _httpClient;
    private readonly SettingsService _settingsService;

    public PlexAuthService(HttpClient httpClient, SettingsService settingsService)
    {
        _httpClient = httpClient;
        _settingsService = settingsService;
    }

    public async Task<PlexPinSession> StartPinLoginAsync(CancellationToken ct = default)
    {
        var clientId = _settingsService.Current.ClientIdentifier;
        using var request = PlexHttpClientFactory.CreateRequest(
            HttpMethod.Post,
            "https://plex.tv/api/v2/pins?strong=true",
            clientId);

        using var response = await _httpClient.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;
        var pinId = root.GetProperty("id").GetInt64();
        var code = root.GetProperty("code").GetString()
            ?? throw new InvalidOperationException("Plex did not return a PIN code.");

        var authUrl =
            $"https://app.plex.tv/auth#?clientID={Uri.EscapeDataString(clientId)}" +
            $"&code={Uri.EscapeDataString(code)}" +
            $"&context%5Bdevice%5D%5Bproduct%5D={Uri.EscapeDataString(PlexHttpClientFactory.ProductName)}";

        return new PlexPinSession
        {
            Id = pinId,
            Code = code,
            AuthUrl = authUrl
        };
    }

    public async Task<string?> PollPinOnceAsync(long pinId, CancellationToken ct = default)
    {
        var clientId = _settingsService.Current.ClientIdentifier;
        using var request = PlexHttpClientFactory.CreateRequest(
            HttpMethod.Get,
            $"https://plex.tv/api/v2/pins/{pinId}",
            clientId);

        using var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        if (doc.RootElement.TryGetProperty("authToken", out var tokenProp) &&
            tokenProp.ValueKind == JsonValueKind.String)
        {
            var token = tokenProp.GetString();
            return string.IsNullOrWhiteSpace(token) ? null : token;
        }

        return null;
    }

    public async Task<string> WaitForPinAuthAsync(long pinId, TimeSpan timeout, CancellationToken ct = default)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(timeout);

        while (!timeoutCts.IsCancellationRequested)
        {
            var token = await PollPinOnceAsync(pinId, timeoutCts.Token);
            if (!string.IsNullOrWhiteSpace(token))
            {
                return token;
            }
            await Task.Delay(TimeSpan.FromSeconds(2), timeoutCts.Token);
        }

        throw new TimeoutException("Plex sign-in timed out before approval.");
    }

    public async Task<PlexUser> GetCurrentUserAsync(string token, CancellationToken ct = default)
    {
        var clientId = _settingsService.Current.ClientIdentifier;
        using var request = PlexHttpClientFactory.CreateRequest(
            HttpMethod.Get,
            "https://plex.tv/api/v2/user",
            clientId,
            token);

        using var response = await _httpClient.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var root = doc.RootElement;

        var hasPlexPass = false;
        if (root.TryGetProperty("subscription", out var sub) &&
            sub.ValueKind == JsonValueKind.Object &&
            sub.TryGetProperty("active", out var activeProp))
        {
            hasPlexPass = activeProp.ValueKind == JsonValueKind.True;
        }

        return new PlexUser
        {
            Id = root.TryGetProperty("id", out var idProp) ? idProp.ToString() : string.Empty,
            Uuid = GetString(root, "uuid"),
            Username = GetString(root, "username"),
            Title = GetString(root, "title"),
            Email = GetString(root, "email"),
            HasPlexPass = hasPlexPass
        };
    }

    public async Task<IReadOnlyList<PlexHomeUser>> GetHomeUsersAsync(string token, CancellationToken ct = default)
    {
        var clientId = _settingsService.Current.ClientIdentifier;
        using var request = PlexHttpClientFactory.CreateRequest(
            HttpMethod.Get,
            "https://plex.tv/api/v2/home/users",
            clientId,
            token);

        using var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            return [];
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        var users = new List<PlexHomeUser>();
        if (doc.RootElement.TryGetProperty("users", out var arr) && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (var u in arr.EnumerateArray())
            {
                users.Add(new PlexHomeUser
                {
                    Id = u.TryGetProperty("id", out var idProp) ? idProp.ToString() : string.Empty,
                    Uuid = GetString(u, "uuid"),
                    Title = GetString(u, "title"),
                    Username = GetString(u, "username"),
                    IsAdmin = GetBool(u, "admin"),
                    IsProtected = GetBool(u, "protected")
                });
            }
        }
        return users;
    }

    public async Task<string> SwitchHomeUserAsync(string token, string userUuid, string? pin = null, CancellationToken ct = default)
    {
        var clientId = _settingsService.Current.ClientIdentifier;
        var url = $"https://plex.tv/api/v2/home/users/{Uri.EscapeDataString(userUuid)}/switch";
        if (!string.IsNullOrWhiteSpace(pin))
        {
            url += $"?pin={Uri.EscapeDataString(pin)}";
        }

        using var request = PlexHttpClientFactory.CreateRequest(HttpMethod.Post, url, clientId, token);
        using var response = await _httpClient.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
        return GetString(doc.RootElement, "authToken");
    }

    private static string GetString(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;

    private static bool GetBool(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.True;
}
