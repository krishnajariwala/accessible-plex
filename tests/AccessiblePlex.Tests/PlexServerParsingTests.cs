using AccessiblePlex.Models;
using AccessiblePlex.Services.Plex;
using Xunit;

namespace AccessiblePlex.Tests;

public sealed class PlexServerParsingTests
{
    [Fact]
    public void ParseResourcesJson_ExtractsOwnedAndInvitedServersWithScopedTokens()
    {
        const string json = """
        [
          {
            "name": "My Home Server",
            "clientIdentifier": "srv-owned-1",
            "provides": "server",
            "owned": true,
            "home": false,
            "presence": true,
            "accessToken": "token-owned-abc",
            "connections": [
              { "protocol": "https", "address": "192.168.1.10", "port": 32400, "uri": "https://192-168-1-10.hash.plex.direct:32400", "local": true, "relay": false, "IPv6": false }
            ]
          },
          {
            "name": "Friend Cinema",
            "clientIdentifier": "srv-shared-2",
            "provides": "server,controller",
            "owned": false,
            "home": false,
            "presence": true,
            "accessToken": "token-shared-xyz",
            "connections": [
              { "protocol": "https", "address": "plex.relay", "port": 443, "uri": "https://relay.plex.tv", "local": false, "relay": true, "IPv6": false },
              { "protocol": "https", "address": "203.0.113.9", "port": 32400, "uri": "https://203-0-113-9.hash.plex.direct:32400", "local": false, "relay": false, "IPv6": false }
            ]
          },
          {
            "name": "Phone Client",
            "clientIdentifier": "client-3",
            "provides": "client,player",
            "owned": true,
            "accessToken": "ignored",
            "connections": []
          }
        ]
        """;

        var servers = PlexServerService.ParseResourcesJson(json);

        Assert.Equal(2, servers.Count);
        Assert.Equal("My Home Server", servers[0].Name);
        Assert.True(servers[0].Owned);
        Assert.Equal("token-owned-abc", servers[0].AccessToken);

        Assert.Equal("Friend Cinema", servers[1].Name);
        Assert.False(servers[1].Owned);
        Assert.Equal("Invited", servers[1].OwnershipLabel);
        Assert.Equal("token-shared-xyz", servers[1].AccessToken);
        Assert.NotEqual(servers[0].AccessToken, servers[1].AccessToken);
    }

    [Fact]
    public void PrioritizeConnections_PrefersDirectHttpsAndBlocksHttpByDefault()
    {
        var conns = new List<PlexConnection>
        {
            new() { Protocol = "http", Uri = "http://192.168.1.50:32400", Local = true, Relay = false },
            new() { Protocol = "https", Uri = "https://relay.example.plex.direct:443", Local = false, Relay = true },
            new() { Protocol = "https", Uri = "https://remote.example.plex.direct:32400", Local = false, Relay = false },
            new() { Protocol = "https", Uri = "https://lan.example.plex.direct:32400", Local = true, Relay = false }
        };

        var strict = PlexServerService.PrioritizeConnections(conns, allowInsecureLanHttp: false);
        Assert.Equal(3, strict.Count);
        Assert.Equal("https://lan.example.plex.direct:32400", strict[0].Uri);
        Assert.Equal("https://remote.example.plex.direct:32400", strict[1].Uri);
        Assert.Equal("https://relay.example.plex.direct:443", strict[2].Uri);

        var withHttp = PlexServerService.PrioritizeConnections(conns, allowInsecureLanHttp: true);
        Assert.Equal(4, withHttp.Count);
        Assert.Equal("http://192.168.1.50:32400", withHttp[3].Uri);
    }
}
