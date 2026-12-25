using System.Text.Json.Nodes;
using AccessiblePlex.Models;
using AccessiblePlex.Services.Ai;
using AccessiblePlex.Services.Audio;
using AccessiblePlex.Services.Security;
using Xunit;

namespace AccessiblePlex.Tests;

public sealed class AudioDescriptionAndAiTests
{
    [Fact]
    public void VisualImpairedFlag_AndBrowseAnnouncementToggle_WorkCorrectly()
    {
        var item = new PlexMediaItem
        {
            Title = "Arrival",
            Type = "movie",
            Year = 2016,
            Server = new PlexServer { Name = "Cinema" },
            MediaVersions =
            [
                new PlexMediaVersion
                {
                    Parts =
                    [
                        new PlexPart
                        {
                            Streams =
                            [
                                new PlexStream { StreamType = 2, Codec = "ac3", Channels = 6, Language = "English", VisualImpaired = true }
                            ]
                        }
                    ]
                }
            ]
        };

        Assert.True(item.HasAudioDescription);
        Assert.Contains("Audio Description available", item.BuildAccessibleSummary(announceAudioDescription: true));
        Assert.DoesNotContain("Audio Description available", item.BuildAccessibleSummary(announceAudioDescription: false));
    }

    [Fact]
    public void ExternalAdService_ParsesVttAndSrtScripts()
    {
        const string vtt = """
        WEBVTT

        00:00:05.000 --> 00:00:09.500
        <i>A lone figure walks down a rain-soaked street.</i>

        00:01:12.250 --> 00:01:15.000
        He pauses beneath a glowing neon sign.
        """;

        var cues = ExternalAdService.ParseScript(vtt);
        Assert.Equal(2, cues.Count);
        Assert.Equal(5.0, cues[0].StartSeconds, 2);
        Assert.Equal("A lone figure walks down a rain-soaked street.", cues[0].Text);
        Assert.Equal(72.25, cues[1].StartSeconds, 2);

        const string srt = """
        1
        00:00:02,000 --> 00:00:04,500
        The door creaks open slowly.
        """;

        var srtCues = ExternalAdService.ParseScript(srt);
        Assert.Single(srtCues);
        Assert.Equal("The door creaks open slowly.", srtCues[0].Text);
    }

    [Fact]
    public void AiVisionService_BuildsAndParsesAllProviders()
    {
        var openAiReq = JsonNode.Parse(AiVisionService.BuildOpenAiPayloadJson("gpt-4o-mini", "AAAA", "Describe"))!;
        Assert.Equal("gpt-4o-mini", openAiReq["model"]!.GetValue<string>());
        Assert.Equal("A car speeds away.", AiVisionService.ParseOpenAiResponse("""{"choices":[{"message":{"content":" A car speeds away. "}}]}"""));

        var gemReq = JsonNode.Parse(AiVisionService.BuildGeminiPayloadJson("BBBB", "Describe"))!;
        Assert.Equal("image/jpeg", gemReq["contents"]![0]!["parts"]![1]!["inline_data"]!["mime_type"]!.GetValue<string>());
        Assert.Equal("She smiles warmly.", AiVisionService.ParseGeminiResponse("""{"candidates":[{"content":{"parts":[{"text":"She smiles warmly."}]}}]}"""));

        var claudeReq = JsonNode.Parse(AiVisionService.BuildClaudePayloadJson("claude-sonnet-4-20250514", "CCCC", "Describe"))!;
        Assert.Equal("base64", claudeReq["messages"]![0]!["content"]![0]!["source"]!["type"]!.GetValue<string>());
        Assert.Equal("Lightning flashes overhead.", AiVisionService.ParseClaudeResponse("""{"content":[{"text":"Lightning flashes overhead."}]}"""));
    }

    [Fact]
    public void SecureCredentialStore_RedactsAiApiKeys()
    {
        var raw = "x-api-key: sk-ant-SECRET header x-goog-api-key: AIzaSECRET Authorization: Bearer sk-proj-SECRET {\"geminiApiKey\":\"GKEY\",\"claudeApiKey\":\"CKEY\",\"openAiApiKey\":\"OKEY\"}";
        var safe = SecureCredentialStore.RedactSensitiveText(raw);

        Assert.DoesNotContain("sk-ant-SECRET", safe);
        Assert.DoesNotContain("AIzaSECRET", safe);
        Assert.DoesNotContain("sk-proj-SECRET", safe);
        Assert.DoesNotContain("GKEY", safe);
        Assert.DoesNotContain("CKEY", safe);
        Assert.DoesNotContain("OKEY", safe);
    }

    [Fact]
    public void ComputeByteDifference_DetectsStaticVsChangedFrames()
    {
        var a = new byte[] { 10, 20, 30, 40 };
        var b = new byte[] { 10, 20, 30, 40 };
        var c = new byte[] { 250, 240, 230, 220 };

        Assert.Equal(0.0, AudioDescriptionEngine.ComputeByteDifference(a, b));
        Assert.True(AudioDescriptionEngine.ComputeByteDifference(a, c) > 0.7);
    }

    [Fact]
    public void BundledAssets_AreLocatedByServices()
    {
        var (piperExe, piperModel) = PiperTtsService.FindPiperAssets();
        Assert.NotNull(piperExe);
        Assert.NotNull(piperModel);

        var llamaExe = LocalAiServerService.FindLlamaServerExe();
        var (modelPath, mmprojPath) = LocalAiServerService.FindModelFiles("SmolVLM2-500M");
        Assert.NotNull(llamaExe);
        Assert.NotNull(modelPath);
        Assert.NotNull(mmprojPath);
    }
}
