namespace AccessiblePlex.Models;

public sealed class PlexUser
{
    public string Id { get; init; } = string.Empty;
    public string Uuid { get; init; } = string.Empty;
    public string Username { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public bool HasPlexPass { get; init; }
}

public sealed class PlexHomeUser
{
    public string Id { get; init; } = string.Empty;
    public string Uuid { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Username { get; init; } = string.Empty;
    public bool IsAdmin { get; init; }
    public bool IsProtected { get; init; }
    public string DisplayName => string.IsNullOrWhiteSpace(Title) ? Username : Title;
}

public sealed class PlexPinSession
{
    public long Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string AuthUrl { get; init; } = string.Empty;
}

public sealed class PlexConnection
{
    public string Protocol { get; init; } = string.Empty;
    public string Address { get; init; } = string.Empty;
    public int Port { get; init; }
    public string Uri { get; init; } = string.Empty;
    public bool Local { get; init; }
    public bool Relay { get; init; }
    public bool IPv6 { get; init; }
}

public sealed class PlexServer
{
    public string Name { get; init; } = string.Empty;
    public string ClientIdentifier { get; init; } = string.Empty;
    public string AccessToken { get; init; } = string.Empty;
    public string SourceTitle { get; init; } = string.Empty;
    public DateTimeOffset? LastSeenAt { get; init; }
    public bool Owned { get; init; }
    public bool Home { get; init; }
    public bool Presence { get; init; }
    public string? BestUri { get; set; }
    public bool IsReachable => !string.IsNullOrWhiteSpace(BestUri);
    public IReadOnlyList<PlexConnection> Connections { get; init; } = [];
    public List<PlexLibrarySection> Libraries { get; set; } = [];
    public string OwnershipLabel => Owned ? "Owned" : "Invited";

    public string StatusDescription
    {
        get
        {
            if (IsReachable) return "Online";
            if (LastSeenAt.HasValue)
            {
                return $"Offline — last seen {LastSeenAt.Value.ToLocalTime():MMM d, yyyy}";
            }
            return "Offline";
        }
    }
}

public sealed class PlexPendingInvite
{
    public long SharedServerId { get; init; }
    public string ServerName { get; init; } = string.Empty;
    public string MachineIdentifier { get; init; } = string.Empty;
    public string OwnerName { get; init; } = string.Empty;
    public string InvitedName { get; init; } = string.Empty;
    public string FriendshipStatus { get; init; } = string.Empty;
    public bool IsReceived { get; init; }

    public string DisplayLabel => IsReceived
        ? $"{ServerName} — from {OwnerName} (Pending)"
        : $"{ServerName} — invited {InvitedName} (Pending)";

    public string AccessibleLabel => IsReceived
        ? $"Incoming invite for server {ServerName} from {OwnerName}"
        : $"Outgoing invite for server {ServerName} to {InvitedName}, pending acceptance";

    public override string ToString() => DisplayLabel;
}

public sealed class PlexAcceptedShare
{
    public long SharedServerId { get; init; }
    public string ServerName { get; init; } = string.Empty;
    public string MachineIdentifier { get; init; } = string.Empty;
    public string PartnerName { get; init; } = string.Empty;
    public bool Owned { get; init; }

    public string DisplayLabel => Owned
        ? $"{ServerName} — shared with {PartnerName}"
        : $"{ServerName} — owned by {PartnerName}";

    public override string ToString() => DisplayLabel;
}

public sealed class PlexLibrarySection
{
    public string Key { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty; // movie, show, artist, photo
    public required PlexServer Server { get; init; }
    public string DisplayLabel => $"{Title} ({Server.Name})";
}

public sealed class PlexMediaItem
{
    public string RatingKey { get; init; } = string.Empty;
    public string Key { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty; // movie, show, season, episode, artist, album, track, collection
    public int? Year { get; init; }
    public string Summary { get; init; } = string.Empty;
    public string ContentRating { get; init; } = string.Empty;
    public double? Rating { get; init; }
    public double? AudienceRating { get; init; }
    public double? UserRating { get; set; }
    public string Tagline { get; init; } = string.Empty;
    public string ThumbPath { get; init; } = string.Empty;
    public string ArtPath { get; init; } = string.Empty;
    public long DurationMs { get; init; }
    public long ViewOffsetMs { get; set; }
    public int ViewCount { get; set; }
    public long LastViewedAt { get; init; }
    public long AddedAt { get; init; }
    public string ParentTitle { get; init; } = string.Empty;
    public string GrandparentTitle { get; init; } = string.Empty;
    public int? Index { get; init; }
    public int? ParentIndex { get; init; }
    public required PlexServer Server { get; init; }

    public IReadOnlyList<PlexMediaVersion> MediaVersions { get; set; } = [];
    public IReadOnlyList<PlexMarker> Markers { get; set; } = [];
    public IReadOnlyList<PlexChapter> Chapters { get; set; } = [];
    public bool? HasAudioDescriptionOverride { get; set; }

    public bool HasAudioDescription =>
        HasAudioDescriptionOverride ?? MediaVersions.Any(v => v.AudioStreams.Any(s => s.IsAudioDescription));

    public bool IsWatched => ViewCount > 0 && ViewOffsetMs == 0;
    public bool IsInProgress => ViewOffsetMs > 0;
    public bool IsVideo => Type is "movie" or "episode";
    public bool IsAudio => Type is "track";
    public bool IsContainer => Type is "show" or "season" or "artist" or "album" or "collection";

    public string DisplayTitle => Type switch
    {
        "episode" when !string.IsNullOrWhiteSpace(GrandparentTitle) =>
            $"{GrandparentTitle} — S{ParentIndex ?? 0:D2}E{Index ?? 0:D2}: {Title}",
        "episode" when ParentIndex.HasValue && Index.HasValue =>
            $"S{ParentIndex:D2}E{Index:D2} — {Title}",
        "track" when Index.HasValue => $"{Index:D2}. {Title}",
        _ => Title
    };

    public string SubtitleText => Type switch
    {
        "movie" => string.Join(" · ", new[]
        {
            Year?.ToString(),
            FormatDuration(DurationMs),
            ContentRating,
            Server.Name
        }.Where(s => !string.IsNullOrWhiteSpace(s))),
        "episode" => string.Join(" · ", new[]
        {
            FormatDuration(DurationMs),
            ViewOffsetMs > 0 ? $"Resume {FormatTime(ViewOffsetMs)}" : null,
            Server.Name
        }.Where(s => !string.IsNullOrWhiteSpace(s))),
        "show" => string.Join(" · ", new[] { Year?.ToString(), "TV Show", Server.Name }.Where(s => !string.IsNullOrWhiteSpace(s))),
        "track" => string.Join(" · ", new[] { GrandparentTitle, ParentTitle, FormatDuration(DurationMs) }.Where(s => !string.IsNullOrWhiteSpace(s))),
        _ => string.Join(" · ", new[] { Year?.ToString(), Type, Server.Name }.Where(s => !string.IsNullOrWhiteSpace(s)))
    };

    public string BadgesText
    {
        get
        {
            var version = MediaVersions.FirstOrDefault();
            if (version is null) return string.Empty;
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(version.VideoQualityLabel)) parts.Add(version.VideoQualityLabel);
            var bestAudio = version.AudioStreams.FirstOrDefault(s => s.IsDolbyAtmos)
                         ?? version.AudioStreams.FirstOrDefault(s => s.Selected)
                         ?? version.AudioStreams.FirstOrDefault();
            if (bestAudio is not null && !string.IsNullOrWhiteSpace(bestAudio.ShortBadge))
            {
                parts.Add(bestAudio.ShortBadge);
            }
            return string.Join(" • ", parts);
        }
    }

    public string AccessibleSummary => BuildAccessibleSummary(announceAudioDescription: true);

    public string BuildAccessibleSummary(bool announceAudioDescription)
    {
        var parts = new List<string> { DisplayTitle };
        if (Year.HasValue && Type is "movie" or "show" or "album")
        {
            parts.Add($"({Year})");
        }
        var badges = BadgesText;
        if (!string.IsNullOrWhiteSpace(badges))
        {
            parts.Add(badges);
        }
        if (announceAudioDescription && HasAudioDescription)
        {
            parts.Add("Audio Description available");
        }
        if (ViewOffsetMs > 0)
        {
            parts.Add($"Resume at {FormatTime(ViewOffsetMs)}");
        }
        else if (IsWatched)
        {
            parts.Add("Watched");
        }
        parts.Add($"Server: {Server.Name}");
        return string.Join(", ", parts);
    }

    public static string FormatTime(long ms)
    {
        if (ms <= 0) return "0:00";
        var ts = TimeSpan.FromMilliseconds(ms);
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes}:{ts.Seconds:D2}";
    }

    public static string FormatDuration(long ms)
    {
        if (ms <= 0) return string.Empty;
        var ts = TimeSpan.FromMilliseconds(ms);
        if (ts.TotalHours >= 1)
        {
            return $"{(int)ts.TotalHours}h {ts.Minutes}m";
        }
        return $"{Math.Max(1, (int)Math.Round(ts.TotalMinutes))}m";
    }
}

public sealed class PlexMediaVersion
{
    public string Id { get; init; } = string.Empty;
    public int Width { get; init; }
    public int Height { get; init; }
    public string VideoResolution { get; init; } = string.Empty;
    public string VideoCodec { get; init; } = string.Empty;
    public string AudioCodec { get; init; } = string.Empty;
    public int AudioChannels { get; init; }
    public string Container { get; init; } = string.Empty;
    public long BitrateKbps { get; init; }
    public long DurationMs { get; init; }
    public IReadOnlyList<PlexPart> Parts { get; init; } = [];

    public IEnumerable<PlexStream> VideoStreams => Parts.SelectMany(p => p.Streams).Where(s => s.StreamType == 1);
    public IEnumerable<PlexStream> AudioStreams => Parts.SelectMany(p => p.Streams).Where(s => s.StreamType == 2);
    public IEnumerable<PlexStream> SubtitleStreams => Parts.SelectMany(p => p.Streams).Where(s => s.StreamType == 3);

    public string VideoQualityLabel
    {
        get
        {
            var res = VideoResolution.ToLowerInvariant() switch
            {
                "4k" => "4K",
                "1080" => "1080p",
                "720" => "720p",
                "480" => "480p",
                "sd" => "SD",
                _ => Height >= 2000 ? "4K" : Height >= 1000 ? "1080p" : Height >= 700 ? "720p" : VideoResolution.ToUpperInvariant()
            };
            var hdr = VideoStreams.FirstOrDefault()?.VideoHdrFormat;
            if (!string.IsNullOrWhiteSpace(hdr) && hdr != "SDR")
            {
                return string.IsNullOrWhiteSpace(res) ? hdr : $"{res} {hdr}";
            }
            return res;
        }
    }

    public string FriendlyLabel
    {
        get
        {
            var bitrate = BitrateKbps > 0 ? $"{BitrateKbps / 1000.0:0.0} Mbps" : string.Empty;
            var bestAudio = AudioStreams.FirstOrDefault()?.ShortBadge ?? AudioCodec.ToUpperInvariant();
            return string.Join(" — ", new[] { VideoQualityLabel, VideoCodec.ToUpperInvariant(), bestAudio, Container.ToUpperInvariant(), bitrate }
                .Where(s => !string.IsNullOrWhiteSpace(s)));
        }
    }
}

public sealed class PlexPart
{
    public string Id { get; init; } = string.Empty;
    public string Key { get; init; } = string.Empty;
    public string File { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public long DurationMs { get; init; }
    public string Container { get; init; } = string.Empty;
    public IReadOnlyList<PlexStream> Streams { get; init; } = [];
}

public sealed class PlexStream
{
    public int Id { get; init; }
    public int StreamType { get; init; } // 1=video, 2=audio, 3=subtitle
    public int? Index { get; init; }
    public string Codec { get; init; } = string.Empty;
    public string Profile { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string DisplayTitle { get; init; } = string.Empty;
    public string ExtendedDisplayTitle { get; init; } = string.Empty;
    public string Language { get; init; } = string.Empty;
    public string LanguageCode { get; init; } = string.Empty;
    public int Channels { get; init; }
    public string AudioChannelLayout { get; init; } = string.Empty;
    public string ColorTrc { get; init; } = string.Empty;
    public string ColorSpace { get; init; } = string.Empty;
    public bool DoviPresent { get; init; }
    public int? DoviProfile { get; init; }
    public bool Forced { get; init; }
    public bool HearingImpaired { get; init; }
    public bool VisualImpaired { get; init; }
    public bool Selected { get; init; }
    public bool Default { get; init; }

    private string CombinedText => $"{Title} {DisplayTitle} {ExtendedDisplayTitle} {Profile} {Codec}".ToLowerInvariant();

    public bool IsTrueHd => Codec.Equals("truehd", StringComparison.OrdinalIgnoreCase);

    public bool IsDolbyAtmos =>
        CombinedText.Contains("atmos", StringComparison.Ordinal) ||
        CombinedText.Contains("joc", StringComparison.Ordinal);

    public bool IsDtsX =>
        CombinedText.Contains("dts:x", StringComparison.Ordinal) ||
        CombinedText.Contains("dts-x", StringComparison.Ordinal) ||
        CombinedText.Contains("dtsx", StringComparison.Ordinal);

    public bool IsDtsHd =>
        CombinedText.Contains("dts-hd", StringComparison.Ordinal) ||
        CombinedText.Contains("dtshd", StringComparison.Ordinal) ||
        Profile.Equals("ma", StringComparison.OrdinalIgnoreCase) && Codec.StartsWith("dts", StringComparison.OrdinalIgnoreCase);

    public bool IsUncompressedPcm =>
        Codec.StartsWith("pcm", StringComparison.OrdinalIgnoreCase) ||
        Codec.Equals("lpcm", StringComparison.OrdinalIgnoreCase) ||
        Codec.Equals("flac", StringComparison.OrdinalIgnoreCase) ||
        Codec.Equals("alac", StringComparison.OrdinalIgnoreCase);

    public bool IsAudioDescription =>
        VisualImpaired ||
        CombinedText.Contains("audio description", StringComparison.Ordinal) ||
        CombinedText.Contains("descriptive", StringComparison.Ordinal) ||
        CombinedText.Contains("visually impaired", StringComparison.Ordinal) ||
        System.Text.RegularExpressions.Regex.IsMatch(Title, @"\b(AD|DVS|VI)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    public string VideoHdrFormat
    {
        get
        {
            if (StreamType != 1) return string.Empty;
            if (DoviPresent)
            {
                return DoviProfile.HasValue ? $"Dolby Vision P{DoviProfile}" : "Dolby Vision";
            }
            if (ColorTrc.Contains("smpte2084", StringComparison.OrdinalIgnoreCase)) return "HDR10";
            if (ColorTrc.Contains("arib-std-b67", StringComparison.OrdinalIgnoreCase)) return "HLG";
            return "SDR";
        }
    }

    public string ShortBadge
    {
        get
        {
            if (StreamType != 2) return Codec.ToUpperInvariant();
            if (IsTrueHd && IsDolbyAtmos) return "TrueHD Atmos";
            if (IsTrueHd) return "Dolby TrueHD";
            if (IsDolbyAtmos) return "DD+ Atmos";
            if (IsDtsX) return "DTS:X";
            if (IsDtsHd) return "DTS-HD MA";
            if (IsUncompressedPcm) return Codec.ToUpperInvariant() + " Lossless";
            return Codec.ToUpperInvariant();
        }
    }

    public string FriendlyLabel
    {
        get
        {
            var lang = !string.IsNullOrWhiteSpace(Language) ? Language
                     : !string.IsNullOrWhiteSpace(LanguageCode) ? LanguageCode.ToUpperInvariant()
                     : "Unknown";

            if (StreamType == 2)
            {
                var codecName = IsTrueHd && IsDolbyAtmos ? "Dolby TrueHD Atmos"
                    : IsTrueHd ? "Dolby TrueHD"
                    : Codec.Equals("eac3", StringComparison.OrdinalIgnoreCase) && IsDolbyAtmos ? "Dolby Digital Plus Atmos"
                    : Codec.Equals("eac3", StringComparison.OrdinalIgnoreCase) ? "Dolby Digital Plus (EAC3)"
                    : Codec.Equals("ac3", StringComparison.OrdinalIgnoreCase) ? "Dolby Digital (AC3)"
                    : IsDtsX ? "DTS:X"
                    : IsDtsHd ? "DTS-HD MA"
                    : Codec.StartsWith("pcm", StringComparison.OrdinalIgnoreCase) ? "Uncompressed LPCM"
                    : Codec.ToUpperInvariant();

                var layout = !string.IsNullOrWhiteSpace(AudioChannelLayout)
                    ? AudioChannelLayout.Replace("(side)", "").Replace("(back)", "").Trim()
                    : Channels switch
                    {
                        8 => "7.1",
                        6 => "5.1",
                        2 => "2.0",
                        1 => "1.0",
                        _ => Channels > 0 ? $"{Channels}ch" : string.Empty
                    };

                var extras = new List<string>();
                if (IsAudioDescription) extras.Add("Audio Description");
                if (!string.IsNullOrWhiteSpace(Title) && !Title.Contains(codecName, StringComparison.OrdinalIgnoreCase))
                {
                    extras.Add(Title);
                }

                var label = $"{lang} — {codecName}";
                if (!string.IsNullOrWhiteSpace(layout)) label += $" {layout}";
                if (extras.Count > 0) label += $" ({string.Join(", ", extras)})";
                return label;
            }

            if (StreamType == 3)
            {
                var format = Codec.ToUpperInvariant() switch
                {
                    "SUBRIP" => "SRT",
                    "ASS" or "SSA" => "ASS/SSA",
                    "PGS" or "HDMV_PGS_SUBTITLE" => "PGS",
                    "VOBSUB" or "DVD_SUBTITLE" => "VobSub",
                    var c => c
                };
                var flags = new List<string>();
                if (Forced) flags.Add("Forced");
                if (HearingImpaired) flags.Add("SDH");
                if (!string.IsNullOrWhiteSpace(Title)) flags.Add(Title);
                var suffix = flags.Count > 0 ? $" ({string.Join(", ", flags)})" : string.Empty;
                return $"{lang} — {format}{suffix}";
            }

            return !string.IsNullOrWhiteSpace(ExtendedDisplayTitle) ? ExtendedDisplayTitle
                 : !string.IsNullOrWhiteSpace(DisplayTitle) ? DisplayTitle
                 : $"{Codec.ToUpperInvariant()} {Title}".Trim();
        }
    }

    public static PlexStream OffSubtitle { get; } = new()
    {
        Id = -1,
        StreamType = 3,
        DisplayTitle = "Off",
        Title = "Off",
        Language = "Off",
        Codec = ""
    };

    public override string ToString() => Id == -1 ? "Subtitles Off" : FriendlyLabel;
}

public sealed class PlexMarker
{
    public string Type { get; init; } = string.Empty; // intro, credits
    public long StartTimeOffsetMs { get; init; }
    public long EndTimeOffsetMs { get; init; }
    public string Label => Type.Equals("credits", StringComparison.OrdinalIgnoreCase) ? "Skip Credits" : "Skip Intro";
}

public sealed class PlexChapter
{
    public string Tag { get; init; } = string.Empty;
    public long StartTimeOffsetMs { get; init; }
    public long EndTimeOffsetMs { get; init; }
    public string DisplayLabel => $"{(string.IsNullOrWhiteSpace(Tag) ? "Chapter" : Tag)} ({PlexMediaItem.FormatTime(StartTimeOffsetMs)})";
    public override string ToString() => DisplayLabel;
}

public sealed class PlexPlaylist
{
    public string RatingKey { get; init; } = string.Empty;
    public string Key { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string PlaylistType { get; init; } = string.Empty; // video, audio
    public int LeafCount { get; init; }
    public required PlexServer Server { get; init; }
    public string DisplayLabel => $"{Title} ({LeafCount} items · {Server.Name})";
}

public sealed class LocalDownloadItem
{
    public string Title { get; init; } = string.Empty;
    public string FilePath { get; init; } = string.Empty;
    public long SizeBytes { get; init; }
    public string ServerName { get; init; } = string.Empty;
    public string DisplayLabel => $"{Title} ({SizeBytes / (1024.0 * 1024.0):0.0} MB)";
}
