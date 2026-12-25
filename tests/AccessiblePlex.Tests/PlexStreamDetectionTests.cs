using AccessiblePlex.Models;
using Xunit;

namespace AccessiblePlex.Tests;

public sealed class PlexStreamDetectionTests
{
    [Fact]
    public void TrueHdAtmosStream_IsDetectedAndLabeledCleanly()
    {
        var stream = new PlexStream
        {
            StreamType = 2,
            Codec = "truehd",
            Channels = 8,
            AudioChannelLayout = "7.1",
            Language = "English",
            DisplayTitle = "English (TRUEHD 7.1 Atmos)",
            ExtendedDisplayTitle = "Dolby TrueHD Atmos 7.1 (English)"
        };

        Assert.True(stream.IsTrueHd);
        Assert.True(stream.IsDolbyAtmos);
        Assert.Equal("TrueHD Atmos", stream.ShortBadge);
        Assert.Contains("Dolby TrueHD Atmos", stream.FriendlyLabel);
        Assert.Contains("7.1", stream.FriendlyLabel);
    }

    [Fact]
    public void Eac3AtmosAndAudioDescription_AreDetected()
    {
        var ddPlusAtmos = new PlexStream
        {
            StreamType = 2,
            Codec = "eac3",
            Channels = 6,
            Language = "English",
            Title = "EAC3 5.1 Atmos JOC"
        };
        Assert.False(ddPlusAtmos.IsTrueHd);
        Assert.True(ddPlusAtmos.IsDolbyAtmos);
        Assert.Equal("DD+ Atmos", ddPlusAtmos.ShortBadge);

        var ad = new PlexStream
        {
            StreamType = 2,
            Codec = "ac3",
            Channels = 6,
            Language = "English",
            Title = "Audio Description"
        };
        Assert.True(ad.IsAudioDescription);
        Assert.Contains("Audio Description", ad.FriendlyLabel);
    }

    [Fact]
    public void DtsXAndUncompressedLpcm_AreDetected()
    {
        var dtsX = new PlexStream
        {
            StreamType = 2,
            Codec = "dca",
            Profile = "ma",
            Channels = 8,
            Language = "English",
            DisplayTitle = "DTS:X Master Audio 7.1"
        };
        Assert.True(dtsX.IsDtsX);
        Assert.Equal("DTS:X", dtsX.ShortBadge);

        var lpcm = new PlexStream
        {
            StreamType = 2,
            Codec = "pcm_s24le",
            Channels = 8,
            Language = "English"
        };
        Assert.True(lpcm.IsUncompressedPcm);
        Assert.Contains("Uncompressed LPCM", lpcm.FriendlyLabel);
    }

    [Fact]
    public void VideoHdrAndSubtitleLabels_AreAccurate()
    {
        var dv = new PlexStream { StreamType = 1, DoviPresent = true, DoviProfile = 8 };
        Assert.Equal("Dolby Vision P8", dv.VideoHdrFormat);

        var hdr10 = new PlexStream { StreamType = 1, ColorTrc = "smpte2084" };
        Assert.Equal("HDR10", hdr10.VideoHdrFormat);

        var pgs = new PlexStream { StreamType = 3, Codec = "pgs", Language = "English", Forced = true };
        Assert.Contains("PGS", pgs.FriendlyLabel);
        Assert.Contains("Forced", pgs.FriendlyLabel);
    }

    [Fact]
    public void MediaItemCardVm_AndUiScaleNormalization_ExposeCleanBadges()
    {
        var item = new PlexMediaItem
        {
            Title = "Test 4K Movie",
            Type = "movie",
            AudienceRating = 8.7,
            ViewCount = 0,
            ViewOffsetMs = 0,
            Server = new PlexServer { Name = "MyServer" },
            MediaVersions =
            [
                new PlexMediaVersion
                {
                    VideoResolution = "4k",
                    Parts =
                    [
                        new PlexPart
                        {
                            Streams =
                            [
                                new PlexStream { StreamType = 1, ColorTrc = "smpte2084" },
                                new PlexStream { StreamType = 2, Codec = "truehd", DisplayTitle = "TrueHD 7.1 Atmos" }
                            ]
                        }
                    ]
                }
            ]
        };

        var vm = new AccessiblePlex.ViewModels.MediaItemCardVm(item);
        Assert.Equal("4K HDR10", vm.ResolutionBadge);
        Assert.Equal("TrueHD Atmos", vm.AudioBadge);
        Assert.Equal("★ 8.7", vm.RatingText);
        Assert.True(vm.ShowUnwatchedDot);
        Assert.False(vm.IsEpisode);

        Assert.Equal(100, AccessiblePlex.Services.SettingsService.NormalizeUiScale(80));
        Assert.Equal(125, AccessiblePlex.Services.SettingsService.NormalizeUiScale(125));
        Assert.Equal(150, AccessiblePlex.Services.SettingsService.NormalizeUiScale(200));
    }
}
