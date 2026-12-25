using System.Net.Http;
using System.Security.Authentication;

namespace AccessiblePlex.Services.Plex;

public static class PlexHttpClientFactory
{
    public const string ProductName = "Accessible Plex";
    public const string AppVersion = "1.0.0";

    public static HttpClient CreateClient(TimeSpan? timeout = null)
    {
        var handler = new SocketsHttpHandler
        {
            SslOptions = new System.Net.Security.SslClientAuthenticationOptions
            {
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            },
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            AutomaticDecompression = System.Net.DecompressionMethods.All
        };

        return new HttpClient(handler)
        {
            Timeout = timeout ?? TimeSpan.FromSeconds(20)
        };
    }

    public static HttpRequestMessage CreateRequest(
        HttpMethod method,
        string url,
        string clientIdentifier,
        string? token = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.TryAddWithoutValidation("X-Plex-Product", ProductName);
        request.Headers.TryAddWithoutValidation("X-Plex-Version", AppVersion);
        request.Headers.TryAddWithoutValidation("X-Plex-Platform", "Windows");
        request.Headers.TryAddWithoutValidation("X-Plex-Platform-Version", Environment.OSVersion.Version.ToString());
        request.Headers.TryAddWithoutValidation("X-Plex-Device", "Windows PC");
        request.Headers.TryAddWithoutValidation("X-Plex-Device-Name", Environment.MachineName);
        request.Headers.TryAddWithoutValidation("X-Plex-Client-Identifier", clientIdentifier);

        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.TryAddWithoutValidation("X-Plex-Token", token);
        }

        return request;
    }
}
