using System.Text;
using System.Text.Json.Nodes;
using AccessiblePlex.Services;
using AccessiblePlex.Services.Audio;
using AccessiblePlex.Services.Playback;
using Xunit;

namespace AccessiblePlex.Tests;

public sealed class MpvIpcAndEarconTests
{
    [Fact]
    public void BuildCommandJson_SerializesHeadersAndBooleansCleanly()
    {
        var json = MpvIpcClient.BuildCommandJson(
            ["set_property", "http-header-fields", new[] { "X-Plex-Token: tok123", "X-Plex-Client-Identifier: cid" }],
            7);

        var node = JsonNode.Parse(json)!;
        Assert.Equal(7, node["request_id"]!.GetValue<int>());
        var cmd = node["command"]!.AsArray();
        Assert.Equal("set_property", cmd[0]!.GetValue<string>());
        Assert.Equal("http-header-fields", cmd[1]!.GetValue<string>());
        Assert.Equal(2, cmd[2]!.AsArray().Count);
        Assert.Equal("X-Plex-Token: tok123", cmd[2]![0]!.GetValue<string>());

        var exclJson = MpvIpcClient.BuildCommandJson(["set_property", "audio-exclusive", true], 8);
        var exclNode = JsonNode.Parse(exclJson)!;
        Assert.True(exclNode["command"]![2]!.GetValue<bool>());

        var releaseJson = MpvIpcClient.BuildCommandJson(["set_property", "aid", "no"], 9);
        var releaseNode = JsonNode.Parse(releaseJson)!;
        Assert.Equal("aid", releaseNode["command"]![1]!.GetValue<string>());
        Assert.Equal("no", releaseNode["command"]![2]!.GetValue<string>());

        var reloadJson = MpvIpcClient.BuildCommandJson(["ao-reload"], 10);
        var reloadNode = JsonNode.Parse(reloadJson)!;
        Assert.Equal("ao-reload", reloadNode["command"]![0]!.GetValue<string>());

        var volJson = MpvIpcClient.BuildCommandJson(["set_property", "volume", 85.0], 11);
        var volNode = JsonNode.Parse(volJson)!;
        Assert.Equal("volume", volNode["command"]![1]!.GetValue<string>());
        Assert.Equal(85.0, volNode["command"]![2]!.GetValue<double>());

        var muteJson = MpvIpcClient.BuildCommandJson(["set_property", "mute", true], 12);
        var muteNode = JsonNode.Parse(muteJson)!;
        Assert.Equal("mute", muteNode["command"]![1]!.GetValue<string>());
        Assert.True(muteNode["command"]![2]!.GetValue<bool>());

        Assert.Equal(0, MpvPlayerService.ClampVolume(-20));
        Assert.Equal(130, MpvPlayerService.ClampVolume(175));
        Assert.Equal(85, MpvPlayerService.ClampVolume(84.6));
    }

    [Fact]
    public void ParseAudioDeviceList_ExtractsWasapiEndpoints()
    {
        var data = JsonNode.Parse("""
        [
          { "name": "auto", "description": "Autoselect device" },
          { "name": "wasapi/{1111-2222}", "description": "Denon AVR-X3800H (HDMI)" }
        ]
        """);

        var devices = MpvIpcClient.ParseAudioDeviceList(data);
        Assert.Equal(2, devices.Count);
        Assert.Equal("wasapi/{1111-2222}", devices[1].Name);
        Assert.Contains("Denon AVR", devices[1].Description);
    }

    [Fact]
    public void EarconService_GeneratesValidRiffWaveForEveryCue()
    {
        var tempDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"aplex-earcon-{Guid.NewGuid():N}");
        try
        {
            var settings = new SettingsService(tempDir);
            var earcons = new EarconService(settings);

            foreach (var cue in Enum.GetValues<EarconCue>())
            {
                Assert.True(earcons.UsesEmbeddedAsset(cue), $"Cue {cue} should use embedded ElevenLabs WAV.");
                var wav = earcons.GetOrBuildWav(cue);
                Assert.True(wav.Length > 44, $"Cue {cue} WAV too short.");
                Assert.Equal("RIFF", Encoding.ASCII.GetString(wav, 0, 4));
                Assert.Equal("WAVE", Encoding.ASCII.GetString(wav, 8, 4));
                Assert.Equal("fmt ", Encoding.ASCII.GetString(wav, 12, 4));
                Assert.Equal("data", Encoding.ASCII.GetString(wav, 36, 4));

                // Verify 2-channel 44.1 kHz 16-bit TRUE stereo (L != R)
                Assert.Equal(2, BitConverter.ToInt16(wav, 22));
                Assert.Equal(44100, BitConverter.ToInt32(wav, 24));
                Assert.Equal(16, BitConverter.ToInt16(wav, 34));

                var hasStereoDiff = false;
                for (var offset = 44; offset + 3 < wav.Length; offset += 4)
                {
                    var left = BitConverter.ToInt16(wav, offset);
                    var right = BitConverter.ToInt16(wav, offset + 2);
                    if (left != right)
                    {
                        hasStereoDiff = true;
                        break;
                    }
                }
                Assert.True(hasStereoDiff, $"Cue {cue} must contain genuine stereo L/R separation.");

                if (cue == EarconCue.AppStartup)
                {
                    var dataBytes = BitConverter.ToInt32(wav, 40);
                    var durationSec = dataBytes / (44100.0 * 2 * 2);
                    Assert.True(durationSec >= 1.5, $"AppStartup should be a movie-like intro (>=1.5s), got {durationSec:0.00}s.");
                }
            }
        }
        finally
        {
            if (System.IO.Directory.Exists(tempDir)) System.IO.Directory.Delete(tempDir, true);
        }
    }
}
