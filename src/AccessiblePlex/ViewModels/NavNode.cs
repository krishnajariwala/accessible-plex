using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using AccessiblePlex.Models;

namespace AccessiblePlex.ViewModels;

public enum NavNodeKind
{
    Home,
    Search,
    Playlists,
    Downloads,
    Server,
    Library,
    Collections,
    PlaylistItem,
    Invites,
    SwitchUser,
    Settings
}

public sealed partial class NavNode : ObservableObject
{
    public required string Title { get; init; }
    public required NavNodeKind Kind { get; init; }
    public string AccessibleLabel { get; init; } = string.Empty;
    public PlexServer? Server { get; init; }
    public PlexLibrarySection? Library { get; init; }
    public PlexPlaylist? Playlist { get; init; }

    [ObservableProperty]
    private bool _isExpanded;

    public ObservableCollection<NavNode> Children { get; } = [];

    public string SpokenName => string.IsNullOrWhiteSpace(AccessibleLabel) ? Title : AccessibleLabel;
    public override string ToString() => SpokenName;
}
