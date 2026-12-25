using System.IO;
using AccessiblePlex.Models;
using AccessiblePlex.Services;
using AccessiblePlex.Services.Plex;
using AccessiblePlex.Services.Security;
using Xunit;

namespace AccessiblePlex.Tests;

public sealed class SecurityAndUrlTests
{
    [Fact]
    public void SecureCredentialStore_RoundTripsEncryptedWithDpapiAndClears()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"aplex-test-{Guid.NewGuid():N}");
        try
        {
            var store = new SecureCredentialStore(tempDir);
            var creds = new StoredCredentials
            {
                AuthToken = "super-secret-plex-token-123",
                Username = "TestUser",
                Email = "test@example.com",
                UserId = "42"
            };

            store.Save(creds);
            var rawBytes = File.ReadAllBytes(store.CredentialsPath);
            var rawText = System.Text.Encoding.UTF8.GetString(rawBytes);
            Assert.DoesNotContain("super-secret-plex-token-123", rawText);

            var loaded = store.Load();
            Assert.NotNull(loaded);
            Assert.Equal("super-secret-plex-token-123", loaded.AuthToken);
            Assert.Equal("TestUser", loaded.Username);

            store.Clear();
            Assert.False(File.Exists(store.CredentialsPath));
            Assert.Null(store.Load());
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void RedactSensitiveText_StripsTokens()
    {
        var raw = "Request failed for https://srv:32400/library?X-Plex-Token=SECRET123&foo=bar header X-Plex-Token: ABC999 {\"authToken\":\"XYZ789\"}";
        var safe = SecureCredentialStore.RedactSensitiveText(raw);

        Assert.DoesNotContain("SECRET123", safe);
        Assert.DoesNotContain("ABC999", safe);
        Assert.DoesNotContain("XYZ789", safe);
        Assert.Contains("[REDACTED]", safe);
    }

    [Fact]
    public void DirectPlayUrl_OmitsTokenFromQueryString()
    {
        var server = new PlexServer
        {
            Name = "Shared",
            AccessToken = "srv-token-secret",
            BestUri = "https://shared.example.plex.direct:32400"
        };
        var part = new PlexPart { Key = "/library/parts/555/123/file.mkv" };

        var url = PlexLibraryService.BuildDirectPlayUrl(server, part);
        Assert.Equal("https://shared.example.plex.direct:32400/library/parts/555/123/file.mkv", url);
        Assert.DoesNotContain("srv-token-secret", url);
        Assert.DoesNotContain("X-Plex-Token", url);
    }

    [Fact]
    public void TimelineUrl_FormatsMsAndStateProperly()
    {
        var server = new PlexServer
        {
            Name = "Home",
            AccessToken = "tok",
            BestUri = "https://home.example.plex.direct:32400"
        };

        var url = PlexTimelineService.BuildTimelineUrl(server, "19387", "paused", 840000, 5771872);
        Assert.Contains("/:/timeline?", url);
        Assert.Contains("ratingKey=19387", url);
        Assert.Contains("state=paused", url);
        Assert.Contains("time=840000", url);
        Assert.Contains("duration=5771872", url);
    }

    [Fact]
    public void ResolveSafeDownloadPath_PreventsDirectoryTraversal()
    {
        var root = Path.Combine(Path.GetTempPath(), "aplex-dl-root");
        var resolved = SettingsService.ResolveSafeDownloadPath(root, @"..\..\evil\movie:4k?.mkv");
        Assert.StartsWith(Path.GetFullPath(root), resolved, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("..", resolved);
        Assert.Equal(Path.GetFullPath(root), Path.GetDirectoryName(resolved));
    }
}
