using System.IO;
using System.Security.Cryptography;
using AccessiblePlex.Services.Updates;
using Xunit;

namespace AccessiblePlex.Tests;

public sealed class AppUpdateTests
{
    [Fact]
    public void ParseLatestReleaseJson_PrefersAppOnlyUpdaterWhenNewer()
    {
        const string json = """
        {
          "tag_name": "v1.1.0",
          "draft": false,
          "prerelease": false,
          "html_url": "https://github.com/krishnajariwala/accessible-plex/releases/tag/v1.1.0",
          "body": "- Faster AI AD\n- Bug fixes",
          "assets": [
            { "name": "AccessiblePlex-Setup-1.1.0.exe", "browser_download_url": "https://github.com/krishnajariwala/accessible-plex/releases/download/v1.1.0/AccessiblePlex-Setup-1.1.0.exe" },
            { "name": "AccessiblePlex-Update-1.1.0.exe", "browser_download_url": "https://github.com/krishnajariwala/accessible-plex/releases/download/v1.1.0/AccessiblePlex-Update-1.1.0.exe" },
            { "name": "SHA256SUMS.txt", "browser_download_url": "https://github.com/krishnajariwala/accessible-plex/releases/download/v1.1.0/SHA256SUMS.txt" }
          ]
        }
        """;

        var update = AppUpdateService.ParseLatestReleaseJson(json, new Version(1, 0, 0));
        Assert.NotNull(update);
        Assert.Equal(new Version(1, 1, 0), update.Version);
        Assert.True(update.IsAppOnlyUpdate);
        Assert.Equal("AccessiblePlex-Update-1.1.0.exe", update.AssetFileName);
        Assert.NotNull(update.Sha256SumsUrl);

        var same = AppUpdateService.ParseLatestReleaseJson(json, new Version(1, 1, 0));
        Assert.Null(same);
    }

    [Fact]
    public void ParseSha256Sums_AndVerifyFileSha256_DetectTampering()
    {
        var tmpFile = Path.GetTempFileName();
        try
        {
            File.WriteAllText(tmpFile, "hello accessible plex updater");
            var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(tmpFile))).ToLowerInvariant();
            var sums = $"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa  AccessiblePlex-Setup-1.0.1.exe\n{hash}  AccessiblePlex-Update-1.0.1.exe\n";

            var parsed = AppUpdateService.ParseSha256Sums(sums, "AccessiblePlex-Update-1.0.1.exe");
            Assert.Equal(hash, parsed);
            Assert.True(AppUpdateService.VerifyFileSha256(tmpFile, parsed!));
            Assert.False(AppUpdateService.VerifyFileSha256(tmpFile, "0000000000000000000000000000000000000000000000000000000000000000"));
        }
        finally
        {
            File.Delete(tmpFile);
        }
    }
}
