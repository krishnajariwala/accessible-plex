using System.Collections.Concurrent;
using System.Net.Http;
using System.Text.Json;
using AccessiblePlex.Models;

namespace AccessiblePlex.Services.Plex;

public sealed class PlexLibraryService
{
    private readonly HttpClient _httpClient;
    private readonly SettingsService _settingsService;
    private readonly ConcurrentDictionary<string, byte[]> _artworkCache = new();
    private readonly ConcurrentDictionary<string, bool> _showAdCache = new();

    public PlexLibraryService(HttpClient httpClient, SettingsService settingsService)
    {
        _httpClient = httpClient;
        _settingsService = settingsService;
    }

    public async Task<IReadOnlyList<PlexLibrarySection>> GetSectionsAsync(PlexServer server, CancellationToken ct = default)
    {
        if (!server.IsReachable) return [];
        var json = await GetJsonAsync(server, "/library/sections", ct);
        if (json is null) return [];

        using var doc = JsonDocument.Parse(json);
        var list = new List<PlexLibrarySection>();
        if (TryGetContainerArray(doc.RootElement, "Directory", out var dirs))
        {
            foreach (var d in dirs.EnumerateArray())
            {
                var type = GetString(d, "type");
                if (type is not ("movie" or "show" or "artist")) continue;
                list.Add(new PlexLibrarySection
                {
                    Key = GetString(d, "key"),
                    Title = GetString(d, "title"),
                    Type = type,
                    Server = server
                });
            }
        }
        server.Libraries = list;
        return list;
    }

    public async Task<IReadOnlyList<PlexMediaItem>> GetUnifiedContinueWatchingAsync(
        IEnumerable<PlexServer> servers,
        CancellationToken ct = default)
    {
        var reachable = servers.Where(s => s.IsReachable).ToList();
        var tasks = reachable.Select(async server =>
        {
            try
            {
                var json = await GetJsonAsync(server, "/hubs/continueWatching", ct);
                if (json is null) return new List<PlexMediaItem>();
                return ParseHubMetadataItems(json, server);
            }
            catch
            {
                return [];
            }
        });

        var all = (await Task.WhenAll(tasks)).SelectMany(x => x).ToList();
        return all
            .GroupBy(i => $"{i.Server.ClientIdentifier}:{i.RatingKey}")
            .Select(g => g.First())
            .OrderByDescending(i => i.LastViewedAt)
            .ThenByDescending(i => i.AddedAt)
            .ToList();
    }

    public async Task<IReadOnlyList<PlexMediaItem>> GetUnifiedRecentlyAddedAsync(
        IEnumerable<PlexServer> servers,
        int limitPerServer = 20,
        CancellationToken ct = default)
    {
        var reachable = servers.Where(s => s.IsReachable).ToList();
        var tasks = reachable.Select(async server =>
        {
            try
            {
                var json = await GetJsonAsync(server,
                    $"/library/recentlyAdded?X-Plex-Container-Start=0&X-Plex-Container-Size={limitPerServer}", ct);
                if (json is null) return new List<PlexMediaItem>();
                return ParseMetadataItems(json, server);
            }
            catch
            {
                return [];
            }
        });

        return (await Task.WhenAll(tasks))
            .SelectMany(x => x)
            .OrderByDescending(i => i.AddedAt)
            .Take(60)
            .ToList();
    }

    public async Task<IReadOnlyList<PlexMediaItem>> SearchAllServersAsync(
        IEnumerable<PlexServer> servers,
        string query,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];
        var encoded = Uri.EscapeDataString(query.Trim());
        var reachable = servers.Where(s => s.IsReachable).ToList();

        var tasks = reachable.Select(async server =>
        {
            try
            {
                var json = await GetJsonAsync(server,
                    $"/hubs/search?query={encoded}&limit=25&includeCollections=1", ct);
                if (json is null) return new List<PlexMediaItem>();
                return ParseHubMetadataItems(json, server);
            }
            catch
            {
                return [];
            }
        });

        return (await Task.WhenAll(tasks))
            .SelectMany(x => x)
            .Where(i => i.Type is "movie" or "show" or "episode" or "artist" or "album" or "track" or "collection")
            .OrderBy(i => i.Title.StartsWith(query.Trim(), StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(i => i.DisplayTitle, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<IReadOnlyList<PlexMediaItem>> GetSectionItemsAsync(
        PlexServer server,
        string sectionKey,
        string? sort = null,
        bool unwatchedOnly = false,
        CancellationToken ct = default)
    {
        var query = new List<string> { "includeStreams=1" };
        if (!string.IsNullOrWhiteSpace(sort))
        {
            query.Add($"sort={Uri.EscapeDataString(sort)}");
        }
        if (unwatchedOnly)
        {
            query.Add("unwatched=1");
        }
        var path = $"/library/sections/{Uri.EscapeDataString(sectionKey)}/all?{string.Join("&", query)}";

        var json = await GetJsonAsync(server, path, ct);
        return json is null ? [] : ParseMetadataItems(json, server);
    }

    public async Task<IReadOnlyList<PlexMediaItem>> GetCollectionsAsync(
        PlexServer server,
        string sectionKey,
        CancellationToken ct = default)
    {
        var json = await GetJsonAsync(server, $"/library/sections/{Uri.EscapeDataString(sectionKey)}/collections", ct);
        return json is null ? [] : ParseMetadataItems(json, server);
    }

    public async Task<IReadOnlyList<PlexMediaItem>> GetChildrenAsync(
        PlexServer server,
        string ratingKey,
        CancellationToken ct = default)
    {
        var json = await GetJsonAsync(server, $"/library/metadata/{Uri.EscapeDataString(ratingKey)}/children", ct);
        return json is null ? [] : ParseMetadataItems(json, server);
    }

    public async Task<IReadOnlyList<PlexMediaItem>> GetCollectionItemsAsync(
        PlexServer server,
        string ratingKey,
        CancellationToken ct = default)
    {
        var json = await GetJsonAsync(server, $"/library/collections/{Uri.EscapeDataString(ratingKey)}/children", ct);
        return json is null ? [] : ParseMetadataItems(json, server);
    }

    public async Task<PlexMediaItem?> GetFullMetadataAsync(
        PlexServer server,
        string ratingKey,
        CancellationToken ct = default)
    {
        var json = await GetJsonAsync(server,
            $"/library/metadata/{Uri.EscapeDataString(ratingKey)}?includeMarkers=1&includeChapters=1", ct);
        if (json is null) return null;
        return ParseMetadataItems(json, server).FirstOrDefault();
    }

    public async Task<bool> CheckShowHasAudioDescriptionAsync(
        PlexServer server,
        string showRatingKey,
        CancellationToken ct = default)
    {
        var cacheKey = $"{server.ClientIdentifier}:{showRatingKey}";
        if (_showAdCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        try
        {
            var json = await GetJsonAsync(server,
                $"/library/metadata/{Uri.EscapeDataString(showRatingKey)}/allLeaves?X-Plex-Container-Start=0&X-Plex-Container-Size=1&includeStreams=1",
                ct);
            var hasAd = false;
            if (json is not null)
            {
                var firstEp = ParseMetadataItems(json, server).FirstOrDefault();
                hasAd = firstEp?.HasAudioDescription == true;
            }
            _showAdCache[cacheKey] = hasAd;
            return hasAd;
        }
        catch
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<PlexPlaylist>> GetPlaylistsAsync(
        IEnumerable<PlexServer> servers,
        CancellationToken ct = default)
    {
        var tasks = servers.Where(s => s.IsReachable).Select(async server =>
        {
            try
            {
                var json = await GetJsonAsync(server, "/playlists", ct);
                if (json is null) return new List<PlexPlaylist>();
                using var doc = JsonDocument.Parse(json);
                var list = new List<PlexPlaylist>();
                if (TryGetContainerArray(doc.RootElement, "Metadata", out var arr))
                {
                    foreach (var p in arr.EnumerateArray())
                    {
                        list.Add(new PlexPlaylist
                        {
                            RatingKey = GetString(p, "ratingKey"),
                            Key = GetString(p, "key"),
                            Title = GetString(p, "title"),
                            PlaylistType = GetString(p, "playlistType"),
                            LeafCount = GetInt(p, "leafCount"),
                            Server = server
                        });
                    }
                }
                return list;
            }
            catch
            {
                return [];
            }
        });

        return (await Task.WhenAll(tasks)).SelectMany(x => x).OrderBy(p => p.Title).ToList();
    }

    public async Task<IReadOnlyList<PlexMediaItem>> GetPlaylistItemsAsync(
        PlexPlaylist playlist,
        CancellationToken ct = default)
    {
        var path = !string.IsNullOrWhiteSpace(playlist.Key)
            ? playlist.Key
            : $"/playlists/{Uri.EscapeDataString(playlist.RatingKey)}/items";
        var json = await GetJsonAsync(playlist.Server, path, ct);
        return json is null ? [] : ParseMetadataItems(json, playlist.Server);
    }

    public async Task<bool> SetWatchedStateAsync(
        PlexServer server,
        string ratingKey,
        bool watched,
        CancellationToken ct = default)
    {
        if (!server.IsReachable) return false;
        var action = watched ? "scrobble" : "unscrobble";
        var url = $"{server.BestUri}/:/{action}?identifier=com.plexapp.plugins.library&key={Uri.EscapeDataString(ratingKey)}";
        using var req = PlexHttpClientFactory.CreateRequest(HttpMethod.Get, url, _settingsService.Current.ClientIdentifier, server.AccessToken);
        using var resp = await _httpClient.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public async Task<bool> SetUserRatingAsync(
        PlexServer server,
        string ratingKey,
        double rating0To10,
        CancellationToken ct = default)
    {
        if (!server.IsReachable) return false;
        var clamped = Math.Clamp(rating0To10, 0, 10);
        var url = $"{server.BestUri}/:/rate?identifier=com.plexapp.plugins.library&key={Uri.EscapeDataString(ratingKey)}&rating={clamped:0.#}";
        using var req = PlexHttpClientFactory.CreateRequest(HttpMethod.Get, url, _settingsService.Current.ClientIdentifier, server.AccessToken);
        using var resp = await _httpClient.SendAsync(req, ct);
        return resp.IsSuccessStatusCode;
    }

    public static string BuildDirectPlayUrl(PlexServer server, PlexPart part)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(server.BestUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(part.Key);
        var key = part.Key.StartsWith('/') ? part.Key : "/" + part.Key;
        // Deliberately NO X-Plex-Token in query string; passed via mpv http-header-fields IPC.
        return $"{server.BestUri.TrimEnd('/')}{key}";
    }

    public async Task<byte[]?> DownloadArtworkBytesAsync(
        PlexServer server,
        string relativePath,
        int width = 300,
        int height = 450,
        CancellationToken ct = default)
    {
        if (!server.IsReachable || string.IsNullOrWhiteSpace(relativePath))
        {
            return null;
        }

        var cacheKey = $"{server.ClientIdentifier}:{relativePath}:{width}x{height}";
        if (_artworkCache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        try
        {
            var encodedPath = Uri.EscapeDataString(relativePath);
            var url = $"{server.BestUri}/photo/:/transcode?width={width}&height={height}&minSize=1&upscale=1&url={encodedPath}";
            using var req = PlexHttpClientFactory.CreateRequest(HttpMethod.Get, url, _settingsService.Current.ClientIdentifier, server.AccessToken);
            using var resp = await _httpClient.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode) return null;

            var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
            if (bytes.Length > 0 && _artworkCache.Count < 400)
            {
                _artworkCache[cacheKey] = bytes;
            }
            return bytes;
        }
        catch
        {
            return null;
        }
    }

    private async Task<string?> GetJsonAsync(PlexServer server, string relativePath, CancellationToken ct)
    {
        if (!server.IsReachable) return null;
        var path = relativePath.StartsWith('/') ? relativePath : "/" + relativePath;
        using var req = PlexHttpClientFactory.CreateRequest(
            HttpMethod.Get,
            $"{server.BestUri!.TrimEnd('/')}{path}",
            _settingsService.Current.ClientIdentifier,
            server.AccessToken);
        using var resp = await _httpClient.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode) return null;
        return await resp.Content.ReadAsStringAsync(ct);
    }

    public static List<PlexMediaItem> ParseHubMetadataItems(string json, PlexServer server)
    {
        using var doc = JsonDocument.Parse(json);
        var items = new List<PlexMediaItem>();
        if (TryGetContainerArray(doc.RootElement, "Hub", out var hubs))
        {
            foreach (var hub in hubs.EnumerateArray())
            {
                if (hub.TryGetProperty("Metadata", out var meta) && meta.ValueKind == JsonValueKind.Array)
                {
                    foreach (var el in meta.EnumerateArray())
                    {
                        items.Add(ParseMediaItem(el, server));
                    }
                }
            }
        }
        return items;
    }

    public static List<PlexMediaItem> ParseMetadataItems(string json, PlexServer server)
    {
        using var doc = JsonDocument.Parse(json);
        var items = new List<PlexMediaItem>();
        if (TryGetContainerArray(doc.RootElement, "Metadata", out var meta))
        {
            foreach (var el in meta.EnumerateArray())
            {
                items.Add(ParseMediaItem(el, server));
            }
        }
        return items;
    }

    public static PlexMediaItem ParseMediaItem(JsonElement el, PlexServer server)
    {
        var versions = new List<PlexMediaVersion>();
        if (el.TryGetProperty("Media", out var mediaArr) && mediaArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var m in mediaArr.EnumerateArray())
            {
                versions.Add(ParseMediaVersion(m));
            }
        }

        var markers = new List<PlexMarker>();
        if (el.TryGetProperty("Marker", out var markerArr) && markerArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var mk in markerArr.EnumerateArray())
            {
                var type = GetString(mk, "type");
                if (type is "intro" or "credits")
                {
                    markers.Add(new PlexMarker
                    {
                        Type = type,
                        StartTimeOffsetMs = GetLong(mk, "startTimeOffset"),
                        EndTimeOffsetMs = GetLong(mk, "endTimeOffset")
                    });
                }
            }
        }

        var chapters = new List<PlexChapter>();
        if (el.TryGetProperty("Chapter", out var chArr) && chArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var ch in chArr.EnumerateArray())
            {
                chapters.Add(new PlexChapter
                {
                    Tag = GetString(ch, "tag"),
                    StartTimeOffsetMs = GetLong(ch, "startTimeOffset"),
                    EndTimeOffsetMs = GetLong(ch, "endTimeOffset")
                });
            }
        }

        return new PlexMediaItem
        {
            RatingKey = GetString(el, "ratingKey"),
            Key = GetString(el, "key"),
            Title = GetString(el, "title"),
            Type = GetString(el, "type"),
            Year = el.TryGetProperty("year", out var yr) && yr.TryGetInt32(out var yVal) ? yVal : null,
            Summary = GetString(el, "summary"),
            ContentRating = GetString(el, "contentRating"),
            Rating = GetNullableDouble(el, "rating"),
            AudienceRating = GetNullableDouble(el, "audienceRating"),
            UserRating = GetNullableDouble(el, "userRating"),
            Tagline = GetString(el, "tagline"),
            ThumbPath = GetString(el, "thumb"),
            ArtPath = GetString(el, "art"),
            DurationMs = GetLong(el, "duration"),
            ViewOffsetMs = GetLong(el, "viewOffset"),
            ViewCount = GetInt(el, "viewCount"),
            LastViewedAt = GetLong(el, "lastViewedAt"),
            AddedAt = GetLong(el, "addedAt"),
            ParentTitle = GetString(el, "parentTitle"),
            GrandparentTitle = GetString(el, "grandparentTitle"),
            Index = el.TryGetProperty("index", out var idx) && idx.TryGetInt32(out var iVal) ? iVal : null,
            ParentIndex = el.TryGetProperty("parentIndex", out var pidx) && pidx.TryGetInt32(out var piVal) ? piVal : null,
            Server = server,
            MediaVersions = versions,
            Markers = markers,
            Chapters = chapters
        };
    }

    private static PlexMediaVersion ParseMediaVersion(JsonElement m)
    {
        var parts = new List<PlexPart>();
        if (m.TryGetProperty("Part", out var partArr) && partArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var p in partArr.EnumerateArray())
            {
                var streams = new List<PlexStream>();
                if (p.TryGetProperty("Stream", out var streamArr) && streamArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var s in streamArr.EnumerateArray())
                    {
                        streams.Add(new PlexStream
                        {
                            Id = GetInt(s, "id"),
                            StreamType = GetInt(s, "streamType"),
                            Index = s.TryGetProperty("index", out var sIdx) && sIdx.TryGetInt32(out var sv) ? sv : null,
                            Codec = GetString(s, "codec"),
                            Profile = GetString(s, "profile"),
                            Title = GetString(s, "title"),
                            DisplayTitle = GetString(s, "displayTitle"),
                            ExtendedDisplayTitle = GetString(s, "extendedDisplayTitle"),
                            Language = GetString(s, "language"),
                            LanguageCode = GetString(s, "languageCode"),
                            Channels = GetInt(s, "channels"),
                            AudioChannelLayout = GetString(s, "audioChannelLayout"),
                            ColorTrc = GetString(s, "colorTrc"),
                            ColorSpace = GetString(s, "colorSpace"),
                            DoviPresent = GetBool(s, "DOVIPresent"),
                            DoviProfile = s.TryGetProperty("DOVIProfile", out var dp) && dp.TryGetInt32(out var dpv) ? dpv : null,
                            Forced = GetBool(s, "forced"),
                            HearingImpaired = GetBool(s, "hearingImpaired"),
                            VisualImpaired = GetBoolOrIntOne(s, "visualImpaired"),
                            Selected = GetBool(s, "selected"),
                            Default = GetBool(s, "default")
                        });
                    }
                }

                parts.Add(new PlexPart
                {
                    Id = m.TryGetProperty("id", out var idP) ? idP.ToString() : string.Empty,
                    Key = GetString(p, "key"),
                    File = GetString(p, "file"),
                    SizeBytes = GetLong(p, "size"),
                    DurationMs = GetLong(p, "duration"),
                    Container = GetString(p, "container"),
                    Streams = streams
                });
            }
        }

        return new PlexMediaVersion
        {
            Id = m.TryGetProperty("id", out var mid) ? mid.ToString() : string.Empty,
            Width = GetInt(m, "width"),
            Height = GetInt(m, "height"),
            VideoResolution = GetString(m, "videoResolution"),
            VideoCodec = GetString(m, "videoCodec"),
            AudioCodec = GetString(m, "audioCodec"),
            AudioChannels = GetInt(m, "audioChannels"),
            Container = GetString(m, "container"),
            BitrateKbps = GetLong(m, "bitrate"),
            DurationMs = GetLong(m, "duration"),
            Parts = parts
        };
    }

    private static bool TryGetContainerArray(JsonElement root, string arrayName, out JsonElement array)
    {
        if (root.TryGetProperty("MediaContainer", out var container) &&
            container.TryGetProperty(arrayName, out array) &&
            array.ValueKind == JsonValueKind.Array)
        {
            return true;
        }
        array = default;
        return false;
    }

    private static string GetString(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;

    private static int GetInt(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.TryGetInt32(out var i) ? i : 0;

    private static long GetLong(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.TryGetInt64(out var l) ? l : 0;

    private static bool GetBool(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.True;

    private static bool GetBoolOrIntOne(JsonElement el, string prop)
    {
        if (!el.TryGetProperty(prop, out var v)) return false;
        if (v.ValueKind == JsonValueKind.True) return true;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i)) return i == 1;
        if (v.ValueKind == JsonValueKind.String)
        {
            var s = v.GetString();
            return s == "1" || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }

    private static double? GetNullableDouble(JsonElement el, string prop)
        => el.TryGetProperty(prop, out var v) && v.TryGetDouble(out var d) ? d : null;
}
