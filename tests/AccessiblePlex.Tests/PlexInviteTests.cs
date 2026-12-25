using System.Text.Json.Nodes;
using AccessiblePlex.Services.Plex;
using Xunit;

namespace AccessiblePlex.Tests;

public sealed class PlexInviteTests
{
    [Fact]
    public void ParsePendingInvitesJson_ParsesReceivedPendingInviteShape()
    {
        const string json = """
        [
          {
            "invitedId": 20821651,
            "ownerId": 40086950,
            "type": "received",
            "invited": { "id": 20821651, "title": "krishnaj6", "username": "krishnaj6" },
            "owner": { "id": 40086950, "title": "Krosan606", "username": "Krosan606", "friendlyName": null },
            "friendshipStatus": "pending",
            "sharedServers": [
              {
                "id": 44251781,
                "name": "PlexKrosan606",
                "invitedId": 20821651,
                "machineIdentifier": "a719e7cd28a0ca6159ba9dec4d17862a70db17b0",
                "accepted": false
              }
            ]
          }
        ]
        """;

        var invites = PlexInviteService.ParsePendingInvitesJson(json, isReceived: true);

        Assert.Single(invites);
        var inv = invites[0];
        Assert.Equal(44251781, inv.SharedServerId);
        Assert.Equal("PlexKrosan606", inv.ServerName);
        Assert.Equal("Krosan606", inv.OwnerName);
        Assert.Equal("krishnaj6", inv.InvitedName);
        Assert.True(inv.IsReceived);
        Assert.Contains("PlexKrosan606", inv.AccessibleLabel);
        Assert.Contains("Krosan606", inv.AccessibleLabel);
    }

    [Fact]
    public void ParseAcceptedSharesJson_HandlesOwnedAndReceived()
    {
        const string json = """
        [
          {
            "id": 999,
            "name": "PlexServer",
            "machineIdentifier": "abc123",
            "owner": { "title": "Miguel Madrigal" }
          }
        ]
        """;

        var shares = PlexInviteService.ParseAcceptedSharesJson(json, owned: false);
        Assert.Single(shares);
        Assert.Equal(999, shares[0].SharedServerId);
        Assert.Equal("PlexServer", shares[0].ServerName);
        Assert.Equal("Miguel Madrigal", shares[0].PartnerName);
        Assert.Contains("owned by Miguel Madrigal", shares[0].DisplayLabel);
    }

    [Fact]
    public void BuildSendInvitePayloadJson_SerializesLibrariesAndSettings()
    {
        var json = PlexInviteService.BuildSendInvitePayloadJson(
            "machine-123",
            " friend@example.com ",
            [1, 3],
            allowSync: true,
            allowTuners: false);

        var node = JsonNode.Parse(json)!;
        Assert.Equal("machine-123", node["machineIdentifier"]!.GetValue<string>());
        Assert.Equal("friend@example.com", node["invitedEmail"]!.GetValue<string>());
        Assert.Equal(2, node["librarySectionIds"]!.AsArray().Count);
        Assert.Equal(1, node["settings"]!["allowSync"]!.GetValue<int>());
        Assert.Equal(0, node["settings"]!["allowTuners"]!.GetValue<int>());
    }

    [Fact]
    public void ParseResourcesJson_CapturesSourceTitleAndLastSeenStatus()
    {
        const string json = """
        [
          {
            "name": "PlexServer",
            "clientIdentifier": "srv-1",
            "provides": "server",
            "owned": false,
            "sourceTitle": "Miguel Madrigal",
            "lastSeenAt": "2026-12-16T14:28:33Z",
            "presence": false,
            "accessToken": "tok-1",
            "connections": []
          }
        ]
        """;

        var servers = PlexServerService.ParseResourcesJson(json);
        Assert.Single(servers);
        Assert.Equal("Miguel Madrigal", servers[0].SourceTitle);
        Assert.NotNull(servers[0].LastSeenAt);
        Assert.StartsWith("Offline — last seen", servers[0].StatusDescription);
    }
}
