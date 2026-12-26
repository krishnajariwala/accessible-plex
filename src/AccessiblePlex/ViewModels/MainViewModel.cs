using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AccessiblePlex.Models;
using AccessiblePlex.Services.Audio;
using AccessiblePlex.Services.Plex;
using AccessiblePlex.Services.Security;

namespace AccessiblePlex.ViewModels;

public sealed record SortOption(string Label, string ApiValue)
{
    public override string ToString() => Label;
}

public sealed partial class MainViewModel : ObservableObject
{
    private readonly App _app;
    private readonly Stack<(string Heading, List<PlexMediaItem> Items, PlexLibrarySection? Section)> _history = new();
    private PlexLibrarySection? _currentSection;
    private readonly List<PlexMediaItem> _playQueue = [];
    private int _playQueueIndex = -1;
    private CancellationTokenSource? _downloadCts;
    private CancellationTokenSource? _ambientCts;

    public event Action? FocusContentPaneRequested;
    public event Action? FocusSearchBoxRequested;
    public event Action? FocusDetailPlayRequested;
    public event Action? FocusNowPlayingPaneRequested;

    public ObservableCollection<NavNode> NavigationRoots { get; } = [];
    public ObservableCollection<MediaItemCardVm> ContentItems { get; } = [];
    public ObservableCollection<PlexMediaVersion> AvailableVersions { get; } = [];
    public ObservableCollection<PlexStream> AvailableAudioTracks { get; } = [];
    public ObservableCollection<PlexStream> AvailableSubtitleTracks { get; } = [];
    public ObservableCollection<MediaItemCardVm> DetailChildren { get; } = [];
    public ObservableCollection<LocalDownloadItem> Downloads { get; } = [];

    public IReadOnlyList<PlexServer> ConnectedServers => _servers;
    private List<PlexServer> _servers = [];

    public IReadOnlyList<SortOption> SortOptions { get; } =
    [
        new("Title (A–Z)", "titleSort:asc"),
        new("Recently Added", "addedAt:desc"),
        new("Release Year (Newest)", "year:desc"),
        new("Rating (Highest)", "rating:desc"),
        new("Last Watched", "lastViewedAt:desc")
    ];

    [ObservableProperty] private SortOption _selectedSort;
    [ObservableProperty] private bool _unwatchedOnly;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusMessage = "Starting Accessible Plex...";
    [ObservableProperty] private string _viewHeading = "Home — Continue Watching";
    [ObservableProperty] private string _searchQuery = string.Empty;
    [ObservableProperty] private bool _isSearchBarVisible;

    [ObservableProperty] private bool _isShowingBrowse = true;
    [ObservableProperty] private bool _isShowingDetail;
    [ObservableProperty] private bool _isShowingDownloads;
    [ObservableProperty] private bool _isShowingSettings;
    private string _preSettingsView = "browse";
    private string _preSettingsHeading = string.Empty;

    [ObservableProperty] private bool _isPosterGridView = true;
    [ObservableProperty] private double _uiScaleFactor = 1.0;
    [ObservableProperty] private MediaItemCardVm? _selectedContentItem;
    [ObservableProperty] private MediaItemCardVm? _selectedDetailChild;
    [ObservableProperty] private LocalDownloadItem? _selectedDownload;
    [ObservableProperty] private BitmapImage? _ambientBackdropImage;

    // Detail View
    [ObservableProperty] private PlexMediaItem? _detailItem;
    [ObservableProperty] private BitmapImage? _detailPosterImage;
    [ObservableProperty] private BitmapImage? _detailBackdropImage;
    [ObservableProperty] private string _detailResolutionBadge = string.Empty;
    [ObservableProperty] private string _detailAudioBadge = string.Empty;
    [ObservableProperty] private string _detailRatingText = string.Empty;
    [ObservableProperty] private string _detailDurationText = string.Empty;
    [ObservableProperty] private string _detailContentRating = string.Empty;
    [ObservableProperty] private string _detailServerName = string.Empty;
    [ObservableProperty] private PlexMediaVersion? _selectedVersion;
    [ObservableProperty] private PlexStream? _selectedAudioTrack;
    [ObservableProperty] private PlexStream? _selectedSubtitleTrack;
    [ObservableProperty] private string _playButtonLabel = "Play";
    [ObservableProperty] private string _detailChildrenHeading = string.Empty;
    [ObservableProperty] private double _downloadProgress;
    [ObservableProperty] private bool _isDownloading;

    // Now Playing Bar
    [ObservableProperty] private bool _isMediaPlaying;
    [ObservableProperty] private BitmapImage? _nowPlayingPosterImage;
    [ObservableProperty] private string _nowPlayingAdLabel = "AI AD: Off";
    [ObservableProperty] private bool _detailHasAudioDescription;
    [ObservableProperty] private string _nowPlayingTitle = "Nothing playing";
    [ObservableProperty] private string _nowPlayingTimeText = "0:00 / 0:00";
    [ObservableProperty] private double _nowPlayingProgress;
    [ObservableProperty] private string _nowPlayingPauseLabel = "Pause";
    [ObservableProperty] private string _nowPlayingCodecText = string.Empty;
    [ObservableProperty] private string _nowPlayingExclusiveText = string.Empty;
    [ObservableProperty] private string _nowPlayingVolumeText = "Vol 100%";
    [ObservableProperty] private bool _hasActiveSkipMarker;
    [ObservableProperty] private string _skipMarkerLabel = "Skip Intro";

    [ObservableProperty] private int _pendingInviteCount;
    [ObservableProperty] private string _pendingInviteBannerText = string.Empty;
    public bool HasPendingInvites => PendingInviteCount > 0;

    public bool HasHistory => _history.Count > 0 || IsShowingDetail || IsShowingSettings;
    public bool HasDetailChildren => DetailChildren.Count > 0;
    public bool HasMultipleVersions => AvailableVersions.Count > 1;
    public bool CanResumeDetail => DetailItem is not null && DetailItem.ViewOffsetMs > 0;
    public bool IsCompactListView => !IsPosterGridView;
    public bool HasDetailTagline => !string.IsNullOrWhiteSpace(DetailItem?.Tagline);
    public bool HasDetailResolution => !string.IsNullOrWhiteSpace(DetailResolutionBadge);
    public bool HasDetailAudio => !string.IsNullOrWhiteSpace(DetailAudioBadge);
    public bool HasDetailRating => !string.IsNullOrWhiteSpace(DetailRatingText);
    public bool HasDetailContentRating => !string.IsNullOrWhiteSpace(DetailContentRating);
    public bool HasDetailDuration => !string.IsNullOrWhiteSpace(DetailDurationText);

    public MainViewModel(App app)
    {
        _app = app;
        _selectedSort = SortOptions[0];
        RefreshDisplaySettings();

        _app.PlayerService.StateChanged += OnPlayerStateChanged;
        _app.PlayerService.PlaybackEnded += OnPlaybackEnded;
        _app.AdEngine.StateChanged += () =>
        {
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                NowPlayingAdLabel = _app.AdEngine.IsContinuousAiAdActive ? "AI AD: On" : "AI AD: Off";
            });
        };
        _app.AnnouncementService.MessageAnnounced += msg =>
        {
            Application.Current?.Dispatcher.BeginInvoke(() => StatusMessage = msg);
        };
    }

    partial void OnIsPosterGridViewChanged(bool value)
    {
        OnPropertyChanged(nameof(IsCompactListView));
    }

    partial void OnSelectedContentItemChanged(MediaItemCardVm? value)
    {
        _ = UpdateAmbientBackdropDebouncedAsync(value?.Item);
    }

    public void RefreshDisplaySettings()
    {
        IsPosterGridView = _app.SettingsService.Current.ViewMode == LibraryViewMode.PosterGrid;
        UiScaleFactor = _app.SettingsService.Current.UiScalePercent / 100.0;
    }

    private async Task UpdateAmbientBackdropDebouncedAsync(PlexMediaItem? item)
    {
        _ambientCts?.Cancel();
        _ambientCts?.Dispose();
        if (item is null || (string.IsNullOrWhiteSpace(item.ArtPath) && string.IsNullOrWhiteSpace(item.ThumbPath)))
        {
            return;
        }

        _ambientCts = new CancellationTokenSource();
        var ct = _ambientCts.Token;
        try
        {
            await Task.Delay(180, ct);
            var path = !string.IsNullOrWhiteSpace(item.ArtPath) ? item.ArtPath : item.ThumbPath;
            var bytes = await _app.LibraryService.DownloadArtworkBytesAsync(item.Server, path, 960, 540, ct);
            if (!ct.IsCancellationRequested && bytes is not null)
            {
                AmbientBackdropImage = DecodeBitmap(bytes);
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer selection.
        }
        catch
        {
            // Non-fatal decorative artwork.
        }
    }

    partial void OnSelectedVersionChanged(PlexMediaVersion? value)
    {
        PopulateTracksForVersion(value);
    }

    partial void OnUnwatchedOnlyChanged(bool value)
    {
        _app.EarconService.Play(value ? EarconCue.ToggleOn : EarconCue.ToggleOff);
        if (_currentSection is not null)
        {
            _ = LoadSectionItemsAsync(_currentSection);
        }
    }

    partial void OnSelectedSortChanged(SortOption value)
    {
        _app.EarconService.Play(EarconCue.OptionChanged);
        if (_currentSection is not null)
        {
            _ = LoadSectionItemsAsync(_currentSection);
        }
    }

    public async Task InitializeAsync()
    {
        BuildStaticNavigation();
        RefreshDownloadsList();

        var creds = _app.CredentialStore.Load();
        if (creds is null || string.IsNullOrWhiteSpace(creds.AuthToken) || !_app.SettingsService.Current.HasCompletedSetup)
        {
            StatusMessage = "Welcome to Accessible Plex. Run setup to sign in to your Plex account.";
            _app.AnnouncementService.Announce(StatusMessage, EarconCue.AppStartup);
            return;
        }

        _app.EarconService.Play(EarconCue.AppStartup);
        await DiscoverServersAndLoadHomeAsync(creds.AuthToken);
    }

    public async Task DiscoverServersAndLoadHomeAsync(string accountToken)
    {
        IsBusy = true;
        try
        {
            StatusMessage = "Connecting to your owned and invited Plex servers...";
            var discovered = await _app.ServerService.DiscoverServersAsync(
                accountToken,
                _app.SettingsService.Current.AllowInsecureLanHttpFallback);

            _servers = discovered.ToList();
            var reachable = _servers.Where(s => s.IsReachable).ToList();

            await Task.WhenAll(reachable.Select(s => _app.LibraryService.GetSectionsAsync(s)));

            RebuildNavigationTree();
            await LoadHomeAsync();

            var totalLibs = reachable.Sum(s => s.Libraries.Count);
            await CheckPendingInvitesAsync(accountToken);
            if (PendingInviteCount > 0)
            {
                _app.AnnouncementService.Announce(
                    $"Connected to {reachable.Count} of {_servers.Count} servers. {PendingInviteBannerText}",
                    EarconCue.SkipMarkerAvailable);
            }
            else
            {
                _app.AnnouncementService.Announce(
                    $"Connected to {reachable.Count} of {_servers.Count} Plex servers with {totalLibs} libraries.",
                    EarconCue.Connected);
            }
        }
        catch (Exception ex)
        {
            _app.AnnouncementService.Announce(
                $"Error connecting to Plex: {SecureCredentialStore.RedactSensitiveText(ex.Message)}",
                EarconCue.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task CheckPendingInvitesAsync(string accountToken)
    {
        try
        {
            var invites = await _app.InviteService.GetReceivedPendingInvitesAsync(accountToken);
            PendingInviteCount = invites.Count;
            OnPropertyChanged(nameof(HasPendingInvites));

            if (invites.Count == 1)
            {
                var inv = invites[0];
                PendingInviteBannerText =
                    $"1 pending server invite from {inv.OwnerName} for {inv.ServerName}. Press Ctrl+I to accept.";
            }
            else if (invites.Count > 1)
            {
                var names = string.Join(", ", invites.Select(i => i.ServerName));
                PendingInviteBannerText =
                    $"{invites.Count} pending server invites ({names}). Press Ctrl+I to open Invites and accept.";
            }
            else
            {
                PendingInviteBannerText = string.Empty;
            }
            RebuildNavigationTree();
        }
        catch
        {
            // Non-fatal: keep server browsing working even if invite check fails transiently.
        }
    }

    private void BuildStaticNavigation()
    {
        NavigationRoots.Clear();
        NavigationRoots.Add(new NavNode { Title = "Home (Continue Watching)", Kind = NavNodeKind.Home });
        NavigationRoots.Add(new NavNode { Title = "Search All Servers", Kind = NavNodeKind.Search });
        NavigationRoots.Add(new NavNode { Title = "Playlists (All Servers)", Kind = NavNodeKind.Playlists });
        NavigationRoots.Add(new NavNode { Title = "Offline Downloads", Kind = NavNodeKind.Downloads });
        NavigationRoots.Add(new NavNode { Title = "Invites & Sharing (Ctrl+I)", Kind = NavNodeKind.Invites });
        NavigationRoots.Add(new NavNode { Title = "Switch Plex Home User", Kind = NavNodeKind.SwitchUser });
        NavigationRoots.Add(new NavNode { Title = "Settings", Kind = NavNodeKind.Settings });
    }

    private void RebuildNavigationTree()
    {
        NavigationRoots.Clear();
        NavigationRoots.Add(new NavNode { Title = "Home (Continue Watching)", Kind = NavNodeKind.Home });
        NavigationRoots.Add(new NavNode { Title = "Search All Servers", Kind = NavNodeKind.Search });
        NavigationRoots.Add(new NavNode { Title = "Playlists (All Servers)", Kind = NavNodeKind.Playlists });
        NavigationRoots.Add(new NavNode { Title = "Offline Downloads", Kind = NavNodeKind.Downloads });

        var invitesTitle = PendingInviteCount > 0
            ? $"Invites & Sharing ({PendingInviteCount} Pending)"
            : "Invites & Sharing (Ctrl+I)";
        NavigationRoots.Add(new NavNode
        {
            Title = invitesTitle,
            AccessibleLabel = PendingInviteCount > 0
                ? $"Invites and Sharing, {PendingInviteCount} pending server invites waiting"
                : "Invites and Sharing",
            Kind = NavNodeKind.Invites
        });

        foreach (var server in _servers)
        {
            var ownerSuffix = !server.Owned && !string.IsNullOrWhiteSpace(server.SourceTitle)
                ? $" — {server.SourceTitle}"
                : string.Empty;
            var serverNode = new NavNode
            {
                Title = $"{server.Name}{ownerSuffix} ({server.OwnershipLabel} — {server.StatusDescription})",
                AccessibleLabel = $"{server.Name}{ownerSuffix}, {server.OwnershipLabel} server, {(server.IsReachable ? $"Online, {server.Libraries.Count} libraries" : server.StatusDescription)}",
                Kind = NavNodeKind.Server,
                Server = server,
                IsExpanded = server.IsReachable
            };

            foreach (var lib in server.Libraries)
            {
                serverNode.Children.Add(new NavNode
                {
                    Title = lib.Title,
                    AccessibleLabel = $"{lib.Title} {lib.Type} library on {server.Name}",
                    Kind = NavNodeKind.Library,
                    Server = server,
                    Library = lib
                });
                if (lib.Type is "movie" or "show")
                {
                    serverNode.Children.Add(new NavNode
                    {
                        Title = $"{lib.Title} — Collections",
                        AccessibleLabel = $"Collections in {lib.Title} on {server.Name}",
                        Kind = NavNodeKind.Collections,
                        Server = server,
                        Library = lib
                    });
                }
            }

            NavigationRoots.Add(serverNode);
        }

        NavigationRoots.Add(new NavNode { Title = "Switch Plex Home User", Kind = NavNodeKind.SwitchUser });
        NavigationRoots.Add(new NavNode { Title = "Settings", Kind = NavNodeKind.Settings });
    }

    public async Task ActivateNavNodeAsync(NavNode node)
    {
        _app.EarconService.Play(EarconCue.NavigateOpen);
        IsSearchBarVisible = false;
        IsShowingDownloads = false;
        IsShowingSettings = false;
        OnPropertyChanged(nameof(HasHistory));

        switch (node.Kind)
        {
            case NavNodeKind.Home:
                await LoadHomeAsync();
                FocusContentPaneRequested?.Invoke();
                break;

            case NavNodeKind.Search:
                IsSearchBarVisible = true;
                FocusSearchBoxRequested?.Invoke();
                _app.AnnouncementService.Announce("Search all servers. Type your query and press Enter.");
                break;

            case NavNodeKind.Library when node.Library is not null:
                _currentSection = node.Library;
                await LoadSectionItemsAsync(node.Library);
                FocusContentPaneRequested?.Invoke();
                break;

            case NavNodeKind.Collections when node.Library is not null:
                await LoadCollectionsAsync(node.Library);
                FocusContentPaneRequested?.Invoke();
                break;

            case NavNodeKind.Playlists:
                await LoadPlaylistsAsync();
                FocusContentPaneRequested?.Invoke();
                break;

            case NavNodeKind.PlaylistItem when node.Playlist is not null:
                await LoadPlaylistItemsAsync(node.Playlist);
                FocusContentPaneRequested?.Invoke();
                break;

            case NavNodeKind.Downloads:
                RefreshDownloadsList();
                IsShowingBrowse = false;
                IsShowingDetail = false;
                IsShowingDownloads = true;
                ViewHeading = $"Offline Downloads ({Downloads.Count})";
                _app.AnnouncementService.Announce(ViewHeading);
                break;

            case NavNodeKind.Server:
                node.IsExpanded = !node.IsExpanded;
                break;
        }
    }

    [RelayCommand]
    private async Task LoadHomeAsync()
    {
        _history.Clear();
        _currentSection = null;
        IsShowingDetail = false;
        IsShowingDownloads = false;
        IsShowingSettings = false;
        IsShowingBrowse = true;
        ViewHeading = "Home — Continue Watching & Recently Added";

        var cw = await _app.LibraryService.GetUnifiedContinueWatchingAsync(_servers);
        var recent = await _app.LibraryService.GetUnifiedRecentlyAddedAsync(_servers);

        var combined = cw.Concat(recent)
            .GroupBy(i => $"{i.Server.ClientIdentifier}:{i.RatingKey}")
            .Select(g => g.First())
            .ToList();

        ReplaceContentItems(combined);
        _app.AnnouncementService.Announce($"Home loaded: {cw.Count} to continue watching, {combined.Count} total items across {_servers.Count(s => s.IsReachable)} servers.");
    }

    private async Task LoadSectionItemsAsync(PlexLibrarySection section)
    {
        _history.Clear();
        IsBusy = true;
        IsShowingDetail = false;
        IsShowingDownloads = false;
        IsShowingSettings = false;
        IsShowingBrowse = true;
        ViewHeading = $"{section.Title} ({section.Server.Name})";

        try
        {
            var items = await _app.LibraryService.GetSectionItemsAsync(
                section.Server,
                section.Key,
                SelectedSort.ApiValue,
                UnwatchedOnly);
            ReplaceContentItems(items);
            _app.AnnouncementService.Announce($"{section.Title}: {items.Count} items loaded.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadCollectionsAsync(PlexLibrarySection section)
    {
        _history.Clear();
        _currentSection = null;
        IsBusy = true;
        IsShowingDetail = false;
        IsShowingDownloads = false;
        IsShowingSettings = false;
        IsShowingBrowse = true;
        ViewHeading = $"{section.Title} — Collections ({section.Server.Name})";

        try
        {
            var items = await _app.LibraryService.GetCollectionsAsync(section.Server, section.Key);
            ReplaceContentItems(items);
            _app.AnnouncementService.Announce($"{items.Count} collections found.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadPlaylistsAsync()
    {
        _history.Clear();
        _currentSection = null;
        IsBusy = true;
        IsShowingDetail = false;
        IsShowingDownloads = false;
        IsShowingSettings = false;
        IsShowingBrowse = true;
        ViewHeading = "Playlists (All Servers)";

        try
        {
            var playlists = await _app.LibraryService.GetPlaylistsAsync(_servers);
            var playlistItems = playlists.Select(p => new PlexMediaItem
            {
                RatingKey = p.RatingKey,
                Key = p.Key,
                Title = p.Title,
                Type = "playlist",
                Summary = $"{p.LeafCount} items in {p.PlaylistType} playlist",
                Server = p.Server
            }).ToList();
            ReplaceContentItems(playlistItems);
            _app.AnnouncementService.Announce($"{playlists.Count} playlists loaded across all servers.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadPlaylistItemsAsync(PlexPlaylist playlist)
    {
        var items = await _app.LibraryService.GetPlaylistItemsAsync(playlist);
        ReplaceContentItems(items);
        ViewHeading = $"Playlist: {playlist.Title}";
    }

    [RelayCommand]
    public async Task ExecuteSearchAsync()
    {
        if (string.IsNullOrWhiteSpace(SearchQuery))
        {
            return;
        }

        _history.Clear();
        _currentSection = null;
        IsBusy = true;
        IsShowingDetail = false;
        IsShowingDownloads = false;
        IsShowingSettings = false;
        IsShowingBrowse = true;
        ViewHeading = $"Search Results for \"{SearchQuery.Trim()}\"";

        try
        {
            var results = await _app.LibraryService.SearchAllServersAsync(_servers, SearchQuery);
            ReplaceContentItems(results);
            _app.AnnouncementService.Announce($"Found {results.Count} results for {SearchQuery.Trim()} across all servers.", EarconCue.SearchComplete);
            FocusContentPaneRequested?.Invoke();
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task OpenSelectedContentItemAsync()
    {
        var card = SelectedContentItem;
        if (card is null) return;
        await OpenMediaItemAsync(card.Item);
    }

    public async Task OpenMediaItemAsync(PlexMediaItem item)
    {
        _app.EarconService.Play(EarconCue.NavigateOpen);

        if (item.Type == "playlist")
        {
            PushCurrentBrowseToHistory();
            var items = await _app.LibraryService.GetPlaylistItemsAsync(new PlexPlaylist
            {
                RatingKey = item.RatingKey,
                Key = item.Key,
                Title = item.Title,
                Server = item.Server
            });
            ViewHeading = $"Playlist: {item.Title}";
            ReplaceContentItems(items);
            _app.AnnouncementService.Announce($"{item.Title}: {items.Count} items.");
            return;
        }

        if (item.Type == "collection")
        {
            PushCurrentBrowseToHistory();
            var items = await _app.LibraryService.GetCollectionItemsAsync(item.Server, item.RatingKey);
            ViewHeading = $"Collection: {item.Title}";
            ReplaceContentItems(items);
            _app.AnnouncementService.Announce($"{item.Title}: {items.Count} items.");
            return;
        }

        IsBusy = true;
        try
        {
            var full = await _app.LibraryService.GetFullMetadataAsync(item.Server, item.RatingKey) ?? item;
            DetailItem = full;
            DetailPosterImage = null;
            DetailBackdropImage = null;
            DetailChildren.Clear();
            DetailChildrenHeading = string.Empty;

            AvailableVersions.Clear();
            foreach (var v in full.MediaVersions)
            {
                AvailableVersions.Add(v);
            }
            SelectedVersion = AvailableVersions.FirstOrDefault();
            OnPropertyChanged(nameof(HasMultipleVersions));
            OnPropertyChanged(nameof(CanResumeDetail));

            PlayButtonLabel = full.ViewOffsetMs > 0
                ? $"Resume at {PlexMediaItem.FormatTime(full.ViewOffsetMs)}"
                : (full.IsAudio ? "Play Track" : "Play");

            UpdateDetailBadges(full, SelectedVersion);

            if (full.IsContainer)
            {
                var children = await _app.LibraryService.GetChildrenAsync(full.Server, full.RatingKey);
                foreach (var child in children)
                {
                    var childCard = new MediaItemCardVm(child, _app.SettingsService.Current.AnnounceAudioDescriptionWhileBrowsing);
                    DetailChildren.Add(childCard);
                    _ = childCard.EnsurePosterLoadedAsync(_app.LibraryService, widescreen: child.Type == "episode");
                }
                DetailChildrenHeading = full.Type switch
                {
                    "show" => $"Seasons ({DetailChildren.Count})",
                    "season" => $"Episodes ({DetailChildren.Count})",
                    "artist" => $"Albums ({DetailChildren.Count})",
                    "album" => $"Tracks ({DetailChildren.Count})",
                    _ => $"Items ({DetailChildren.Count})"
                };
            }
            OnPropertyChanged(nameof(HasDetailChildren));

            IsShowingBrowse = false;
            IsShowingDownloads = false;
            IsShowingSettings = false;
            IsShowingDetail = true;
            ViewHeading = full.DisplayTitle;
            OnPropertyChanged(nameof(HasHistory));

            _ = LoadDetailArtworkAsync(full);
            FocusDetailPlayRequested?.Invoke();

            var summary = full.AccessibleSummary;
            if (DetailChildren.Count > 0)
            {
                summary += $". {DetailChildrenHeading}.";
            }
            _app.AnnouncementService.Announce(summary);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadDetailArtworkAsync(PlexMediaItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.ThumbPath))
        {
            var bytes = await _app.LibraryService.DownloadArtworkBytesAsync(item.Server, item.ThumbPath, 340, 510);
            if (bytes is not null) DetailPosterImage = DecodeBitmap(bytes);
        }
        if (!string.IsNullOrWhiteSpace(item.ArtPath))
        {
            var bytes = await _app.LibraryService.DownloadArtworkBytesAsync(item.Server, item.ArtPath, 1280, 720);
            if (bytes is not null) DetailBackdropImage = DecodeBitmap(bytes);
        }
    }

    private void PopulateTracksForVersion(PlexMediaVersion? version)
    {
        AvailableAudioTracks.Clear();
        AvailableSubtitleTracks.Clear();
        AvailableSubtitleTracks.Add(PlexStream.OffSubtitle);

        if (version is null)
        {
            SelectedAudioTrack = null;
            SelectedSubtitleTrack = PlexStream.OffSubtitle;
            return;
        }

        foreach (var a in version.AudioStreams)
        {
            AvailableAudioTracks.Add(a);
        }
        foreach (var s in version.SubtitleStreams)
        {
            AvailableSubtitleTracks.Add(s);
        }

        var settings = _app.SettingsService.Current;
        var preferInMovieAd = settings.PreferAudioDescriptionByDefault &&
                              settings.AdOutputMode == AudioDescriptionOutputMode.MixIntoMovieAudio;

        SelectedAudioTrack = preferInMovieAd
            ? (AvailableAudioTracks.FirstOrDefault(a => a.IsAudioDescription)
               ?? AvailableAudioTracks.FirstOrDefault(a => a.Selected)
               ?? AvailableAudioTracks.FirstOrDefault())
            : (AvailableAudioTracks.FirstOrDefault(a => a.Selected)
               ?? AvailableAudioTracks.FirstOrDefault(a => a.IsTrueHd && a.IsDolbyAtmos)
               ?? AvailableAudioTracks.FirstOrDefault(a => a.IsDolbyAtmos)
               ?? AvailableAudioTracks.FirstOrDefault());
        SelectedSubtitleTrack = AvailableSubtitleTracks.FirstOrDefault(s => s.Selected)
                             ?? PlexStream.OffSubtitle;
        if (DetailItem is not null)
        {
            UpdateDetailBadges(DetailItem, version);
        }
    }

    private void UpdateDetailBadges(PlexMediaItem item, PlexMediaVersion? version)
    {
        DetailResolutionBadge = version?.VideoQualityLabel ?? string.Empty;
        var bestAudio = version?.AudioStreams.FirstOrDefault(s => s.IsDolbyAtmos)
                     ?? version?.AudioStreams.FirstOrDefault(s => s.Selected)
                     ?? version?.AudioStreams.FirstOrDefault();
        DetailAudioBadge = bestAudio?.ShortBadge ?? string.Empty;
        var rating = item.AudienceRating ?? item.Rating;
        DetailRatingText = rating.HasValue && rating.Value > 0 ? $"★ {rating.Value:0.0}" : string.Empty;
        DetailDurationText = PlexMediaItem.FormatDuration(item.DurationMs);
        DetailContentRating = item.ContentRating;
        DetailServerName = item.Server.Name;
        DetailHasAudioDescription = item.HasAudioDescription;

        OnPropertyChanged(nameof(HasDetailTagline));
        OnPropertyChanged(nameof(HasDetailResolution));
        OnPropertyChanged(nameof(HasDetailAudio));
        OnPropertyChanged(nameof(HasDetailRating));
        OnPropertyChanged(nameof(HasDetailContentRating));
        OnPropertyChanged(nameof(HasDetailDuration));
    }

    [RelayCommand]
    public async Task OpenSelectedDetailChildAsync()
    {
        if (SelectedDetailChild is null) return;
        var child = SelectedDetailChild.Item;
        if (child.IsVideo || child.IsAudio)
        {
            // Queue sibling episodes/tracks so auto-advance works.
            _playQueue.Clear();
            _playQueue.AddRange(DetailChildren.Select(c => c.Item));
            _playQueueIndex = _playQueue.IndexOf(child);
            var full = await _app.LibraryService.GetFullMetadataAsync(child.Server, child.RatingKey) ?? child;
            var ver = full.MediaVersions.FirstOrDefault();
            var part = ver?.Parts.FirstOrDefault();
            if (ver is not null && part is not null)
            {
                await PlayDirectAsync(full, ver, part, full.ViewOffsetMs,
                    ver.AudioStreams.FirstOrDefault(a => a.Selected)?.Index,
                    ver.SubtitleStreams.FirstOrDefault(s => s.Selected)?.Index);
                return;
            }
        }
        await OpenMediaItemAsync(child);
    }

    [RelayCommand]
    public async Task PlayDetailItemAsync() => await PlayDetailInternalAsync(resume: true);

    [RelayCommand]
    public async Task PlayDetailFromStartAsync() => await PlayDetailInternalAsync(resume: false);

    private async Task PlayDetailInternalAsync(bool resume)
    {
        if (DetailItem is null) return;
        var ver = SelectedVersion ?? DetailItem.MediaVersions.FirstOrDefault();
        var part = ver?.Parts.FirstOrDefault();
        if (ver is null || part is null)
        {
            // If it's a TV Show/Season/Album, jump into the first child automatically.
            if (DetailChildren.Count > 0)
            {
                SelectedDetailChild = DetailChildren[0];
                await OpenSelectedDetailChildAsync();
                return;
            }
            _app.AnnouncementService.Announce("No playable media file found for this item.", EarconCue.Error);
            return;
        }

        var offset = resume ? DetailItem.ViewOffsetMs : 0;
        var aid = SelectedAudioTrack?.Index;
        var sid = SelectedSubtitleTrack is null || SelectedSubtitleTrack.Id == -1 ? 0 : SelectedSubtitleTrack.Index;
        await PlayDirectAsync(DetailItem, ver, part, offset, aid, sid);
    }

    private async Task PlayDirectAsync(
        PlexMediaItem item,
        PlexMediaVersion version,
        PlexPart part,
        long startOffsetMs,
        int? aid,
        int? sid)
    {
        try
        {
            IsBusy = true;
            await _app.PlayerService.PlayMediaAsync(item.Server, item, version, part, startOffsetMs, aid, sid);
            _app.AdEngine.StartForPlayback(item.HasAudioDescription);
            IsMediaPlaying = true;
            NowPlayingTitle = item.DisplayTitle;
            NowPlayingPosterImage = DetailPosterImage;
            _ = LoadNowPlayingPosterAsync(item);
            FocusNowPlayingPaneRequested?.Invoke();
        }
        catch (Exception ex)
        {
            _app.AnnouncementService.Announce(
                $"Playback error: {SecureCredentialStore.RedactSensitiveText(ex.Message)}",
                EarconCue.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task LoadNowPlayingPosterAsync(PlexMediaItem item)
    {
        if (string.IsNullOrWhiteSpace(item.ThumbPath)) return;
        var bytes = await _app.LibraryService.DownloadArtworkBytesAsync(item.Server, item.ThumbPath, 100, 150);
        if (bytes is not null)
        {
            NowPlayingPosterImage = DecodeBitmap(bytes);
        }
    }

    [RelayCommand]
    public async Task PlaySelectedDownloadAsync()
    {
        if (SelectedDownload is null) return;
        try
        {
            await _app.PlayerService.PlayLocalFileAsync(SelectedDownload.Title, SelectedDownload.FilePath);
            IsMediaPlaying = true;
            NowPlayingTitle = SelectedDownload.Title;
        }
        catch (Exception ex)
        {
            _app.AnnouncementService.Announce($"Could not play offline file: {ex.Message}", EarconCue.Error);
        }
    }

    [RelayCommand]
    public async Task ToggleWatchedAsync()
    {
        var item = IsShowingDetail ? DetailItem : SelectedContentItem?.Item;
        if (item is null) return;

        var targetWatched = !item.IsWatched;
        var ok = await _app.LibraryService.SetWatchedStateAsync(item.Server, item.RatingKey, targetWatched);
        if (ok)
        {
            item.ViewCount = targetWatched ? 1 : 0;
            item.ViewOffsetMs = 0;
            _app.AnnouncementService.Announce(
                targetWatched ? $"Marked {item.DisplayTitle} as watched" : $"Marked {item.DisplayTitle} as unwatched",
                targetWatched ? EarconCue.ToggleOn : EarconCue.ToggleOff);
        }
    }

    [RelayCommand]
    public async Task DownloadDetailItemAsync()
    {
        if (DetailItem is null || IsDownloading) return;
        var ver = SelectedVersion ?? DetailItem.MediaVersions.FirstOrDefault();
        var part = ver?.Parts.FirstOrDefault();
        if (part is null)
        {
            _app.AnnouncementService.Announce("No downloadable file found.", EarconCue.Error);
            return;
        }

        _downloadCts?.Cancel();
        _downloadCts = new CancellationTokenSource();
        IsDownloading = true;
        DownloadProgress = 0;
        _app.AnnouncementService.Announce($"Downloading {DetailItem.DisplayTitle} for offline playback.", EarconCue.OptionChanged);

        try
        {
            var progress = new Progress<double>(pct => DownloadProgress = pct);
            await _app.TimelineService.DownloadMediaFileAsync(
                DetailItem.Server,
                DetailItem,
                part,
                _app.SettingsService.Current.DownloadsFolder,
                progress,
                _downloadCts.Token);
            RefreshDownloadsList();
            _app.AnnouncementService.Announce($"Finished downloading {DetailItem.DisplayTitle}.", EarconCue.SignedIn);
        }
        catch (Exception ex)
        {
            _app.AnnouncementService.Announce($"Download failed: {SecureCredentialStore.RedactSensitiveText(ex.Message)}", EarconCue.Error);
        }
        finally
        {
            IsDownloading = false;
        }
    }

    public void OpenInlineSettings()
    {
        if (!IsShowingSettings)
        {
            _preSettingsView = IsShowingDetail ? "detail" : IsShowingDownloads ? "downloads" : "browse";
            _preSettingsHeading = ViewHeading;
        }
        IsSearchBarVisible = false;
        IsShowingBrowse = false;
        IsShowingDetail = false;
        IsShowingDownloads = false;
        IsShowingSettings = true;
        ViewHeading = "Settings";
        OnPropertyChanged(nameof(HasHistory));
    }

    public void CloseInlineSettings(bool focusContent = true)
    {
        if (!IsShowingSettings) return;
        IsShowingSettings = false;
        IsShowingDetail = _preSettingsView == "detail";
        IsShowingDownloads = _preSettingsView == "downloads";
        IsShowingBrowse = _preSettingsView == "browse" || (!IsShowingDetail && !IsShowingDownloads);
        ViewHeading = string.IsNullOrWhiteSpace(_preSettingsHeading)
            ? "Home — Continue Watching & Recently Added"
            : _preSettingsHeading;
        RefreshDisplaySettings();
        OnPropertyChanged(nameof(HasHistory));
        if (focusContent)
        {
            FocusContentPaneRequested?.Invoke();
        }
    }

    [RelayCommand]
    public void GoBack()
    {
        if (IsShowingSettings)
        {
            _app.EarconService.Play(EarconCue.NavigateBack);
            CloseInlineSettings();
            _app.AnnouncementService.Announce("Closed Settings");
            return;
        }

        if (IsShowingDetail)
        {
            _app.EarconService.Play(EarconCue.NavigateBack);
            IsShowingDetail = false;
            IsShowingBrowse = true;
            ViewHeading = _currentSection is not null ? $"{_currentSection.Title} ({_currentSection.Server.Name})" : "Browse";
            OnPropertyChanged(nameof(HasHistory));
            FocusContentPaneRequested?.Invoke();
            return;
        }

        if (_history.Count > 0)
        {
            _app.EarconService.Play(EarconCue.NavigateBack);
            var prev = _history.Pop();
            _currentSection = prev.Section;
            ViewHeading = prev.Heading;
            ReplaceContentItems(prev.Items);
            OnPropertyChanged(nameof(HasHistory));
            FocusContentPaneRequested?.Invoke();
            _app.AnnouncementService.Announce($"Back to {prev.Heading}");
        }
    }

    [RelayCommand]
    public void ToggleViewMode()
    {
        IsPosterGridView = !IsPosterGridView;
        _app.SettingsService.Current.ViewMode = IsPosterGridView ? LibraryViewMode.PosterGrid : LibraryViewMode.CompactList;
        _app.SettingsService.Save();
        _app.AnnouncementService.Announce(
            IsPosterGridView ? "Switched to Poster Grid view" : "Switched to Compact Accessible List view",
            EarconCue.OptionChanged);
    }

    [RelayCommand] public Task TogglePauseAsync() => _app.PlayerService.TogglePauseAsync();
    [RelayCommand] public Task SeekBackShortAsync() => _app.PlayerService.SeekRelativeAsync(-10);
    [RelayCommand] public Task SeekForwardShortAsync() => _app.PlayerService.SeekRelativeAsync(10);
    [RelayCommand] public Task SeekBackLongAsync() => _app.PlayerService.SeekRelativeAsync(-60);
    [RelayCommand] public Task SeekForwardLongAsync() => _app.PlayerService.SeekRelativeAsync(60);
    [RelayCommand] public Task StopPlaybackAsync() => _app.PlayerService.StopAsync();
    [RelayCommand] public Task ToggleExclusiveAsync() => _app.PlayerService.ToggleAudioExclusiveAsync();
    [RelayCommand] public Task DescribeSceneNowAsync() => _app.AdEngine.DescribeSceneNowAsync();
    [RelayCommand] public Task ToggleContinuousAiAdAsync() => _app.AdEngine.ToggleContinuousAiAdAsync();
    public Task LoadExternalAdFileAsync(string path) => _app.AdEngine.LoadExternalAdFileAsync(path);
    [RelayCommand] public Task VolumeUpAsync() => _app.PlayerService.AdjustVolumeAsync(5);
    [RelayCommand] public Task VolumeDownAsync() => _app.PlayerService.AdjustVolumeAsync(-5);
    [RelayCommand] public Task ToggleMuteAsync() => _app.PlayerService.ToggleMuteAsync();
    [RelayCommand] public Task ToggleFullscreenAsync() => _app.PlayerService.ToggleFullscreenAsync();
    [RelayCommand] public Task SkipActiveMarkerAsync() => _app.PlayerService.SkipActiveMarkerAsync();
    [RelayCommand] public Task CycleSpeedAsync() => _app.PlayerService.CycleSpeedAsync();
    [RelayCommand] public Task AudioDelayMinusAsync() => _app.PlayerService.AdjustAudioDelayAsync(-0.05);
    [RelayCommand] public Task AudioDelayPlusAsync() => _app.PlayerService.AdjustAudioDelayAsync(0.05);
    [RelayCommand] public Task SubDelayMinusAsync() => _app.PlayerService.AdjustSubtitleDelayAsync(-0.1);
    [RelayCommand] public Task SubDelayPlusAsync() => _app.PlayerService.AdjustSubtitleDelayAsync(0.1);
    [RelayCommand] public void AnnouncePlaybackStatus() => _app.PlayerService.AnnounceStatus();

    [RelayCommand]
    public async Task PlayNextInQueueAsync()
    {
        if (_playQueueIndex >= 0 && _playQueueIndex + 1 < _playQueue.Count)
        {
            _playQueueIndex++;
            var next = _playQueue[_playQueueIndex];
            var full = await _app.LibraryService.GetFullMetadataAsync(next.Server, next.RatingKey) ?? next;
            var ver = full.MediaVersions.FirstOrDefault();
            var part = ver?.Parts.FirstOrDefault();
            if (ver is not null && part is not null)
            {
                await PlayDirectAsync(full, ver, part, 0,
                    ver.AudioStreams.FirstOrDefault(a => a.Selected)?.Index,
                    ver.SubtitleStreams.FirstOrDefault(s => s.Selected)?.Index);
            }
        }
    }

    public async Task CycleAudioTrackDuringPlaybackAsync()
    {
        if (AvailableAudioTracks.Count <= 1) return;
        var idx = SelectedAudioTrack is null ? 0 : AvailableAudioTracks.IndexOf(SelectedAudioTrack);
        var next = AvailableAudioTracks[(idx + 1) % AvailableAudioTracks.Count];
        SelectedAudioTrack = next;
        await _app.PlayerService.SetAudioTrackAsync(next.Index ?? 1, next.FriendlyLabel);
    }

    public async Task CycleSubtitleTrackDuringPlaybackAsync()
    {
        if (AvailableSubtitleTracks.Count <= 1) return;
        var idx = SelectedSubtitleTrack is null ? 0 : AvailableSubtitleTracks.IndexOf(SelectedSubtitleTrack);
        var next = AvailableSubtitleTracks[(idx + 1) % AvailableSubtitleTracks.Count];
        SelectedSubtitleTrack = next;
        await _app.PlayerService.SetSubtitleTrackAsync(next.Id == -1 ? null : next.Index, next.ToString());
    }

    private void OnPlayerStateChanged()
    {
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            var p = _app.PlayerService;
            IsMediaPlaying = p.IsPlaying;
            NowPlayingPauseLabel = p.IsPaused ? "Resume" : "Pause";
            var pos = PlexMediaItem.FormatTime((long)(p.PositionSeconds * 1000));
            var dur = PlexMediaItem.FormatTime((long)(p.DurationSeconds * 1000));
            NowPlayingTimeText = $"{pos} / {dur}";
            NowPlayingProgress = p.DurationSeconds > 0 ? Math.Clamp(p.PositionSeconds / p.DurationSeconds * 100.0, 0, 100) : 0;
            NowPlayingCodecText = string.IsNullOrWhiteSpace(p.ActiveAudioCodec) ? "" : p.ActiveAudioCodec.ToUpperInvariant();
            NowPlayingExclusiveText = p.IsAudioExclusiveActive ? "Exclusive" : "Shared";
            NowPlayingVolumeText = p.IsMuted ? "Muted" : $"Vol {p.Volume:0}%";
            HasActiveSkipMarker = p.ActiveMarker is not null;
            if (p.ActiveMarker is not null) SkipMarkerLabel = p.ActiveMarker.Label;
        });
    }

    private void OnPlaybackEnded(PlexMediaItem? endedItem, bool reachedEof)
    {
        Application.Current?.Dispatcher.BeginInvoke(async () =>
        {
            IsMediaPlaying = false;
            if (reachedEof && _app.SettingsService.Current.AutoPlayNextEpisode &&
                _playQueueIndex >= 0 && _playQueueIndex + 1 < _playQueue.Count)
            {
                await PlayNextInQueueAsync();
            }
            else
            {
                FocusContentPaneRequested?.Invoke();
            }
        });
    }

    private void RefreshDownloadsList()
    {
        Downloads.Clear();
        var folder = _app.SettingsService.Current.DownloadsFolder;
        if (!Directory.Exists(folder)) return;
        foreach (var file in Directory.GetFiles(folder))
        {
            var info = new FileInfo(file);
            Downloads.Add(new LocalDownloadItem
            {
                Title = Path.GetFileNameWithoutExtension(file),
                FilePath = file,
                SizeBytes = info.Length
            });
        }
    }

    private void PushCurrentBrowseToHistory()
    {
        _history.Push((ViewHeading, ContentItems.Select(c => c.Item).ToList(), _currentSection));
        OnPropertyChanged(nameof(HasHistory));
    }

    private void ReplaceContentItems(IReadOnlyList<PlexMediaItem> items)
    {
        ContentItems.Clear();
        var announceAd = _app.SettingsService.Current.AnnounceAudioDescriptionWhileBrowsing;
        foreach (var item in items)
        {
            var vm = new MediaItemCardVm(item, announceAd);
            ContentItems.Add(vm);
            _ = vm.EnsurePosterLoadedAsync(_app.LibraryService);
            if (announceAd && item.Type == "show" && !item.HasAudioDescriptionOverride.HasValue)
            {
                _ = CheckShowAdBackgroundAsync(vm);
            }
        }
        if (ContentItems.Count > 0)
        {
            SelectedContentItem = ContentItems[0];
        }
    }

    private async Task CheckShowAdBackgroundAsync(MediaItemCardVm vm)
    {
        var hasAd = await _app.LibraryService.CheckShowHasAudioDescriptionAsync(vm.Item.Server, vm.Item.RatingKey);
        vm.Item.HasAudioDescriptionOverride = hasAd;
        if (hasAd)
        {
            Application.Current?.Dispatcher.BeginInvoke(vm.RefreshAudioDescriptionState);
        }
    }

    private static BitmapImage? DecodeBitmap(byte[] bytes)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            var img = new BitmapImage();
            img.BeginInit();
            img.CacheOption = BitmapCacheOption.OnLoad;
            img.StreamSource = ms;
            img.EndInit();
            img.Freeze();
            return img;
        }
        catch
        {
            return null;
        }
    }
}
