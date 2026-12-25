using System.IO;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using AccessiblePlex.Models;
using AccessiblePlex.Services.Plex;

namespace AccessiblePlex.ViewModels;

public sealed partial class MediaItemCardVm : ObservableObject
{
    public PlexMediaItem Item { get; }

    [ObservableProperty]
    private BitmapImage? _posterImage;

    private readonly bool _announceAd;
    private bool _imageRequested;

    public MediaItemCardVm(PlexMediaItem item, bool announceAd = true)
    {
        Item = item;
        _announceAd = announceAd;
    }

    public string Title => Item.DisplayTitle;
    public string Subtitle => Item.SubtitleText;
    public string Badges => Item.BadgesText;
    public string SummarySnippet => string.IsNullOrWhiteSpace(Item.Summary)
        ? string.Empty
        : (Item.Summary.Length > 155 ? Item.Summary[..155].TrimEnd() + "…" : Item.Summary);
    public string AccessibleName => Item.BuildAccessibleSummary(_announceAd);
    public bool HasAudioDescription => Item.HasAudioDescription;

    public void RefreshAudioDescriptionState()
    {
        OnPropertyChanged(nameof(HasAudioDescription));
        OnPropertyChanged(nameof(AccessibleName));
    }
    public bool IsWatched => Item.IsWatched;
    public bool IsInProgress => Item.IsInProgress;
    public bool IsEpisode => Item.Type == "episode";
    public bool ShowUnwatchedDot => Item.IsVideo && !Item.IsWatched && !Item.IsInProgress;

    public string ResolutionBadge => Item.MediaVersions.FirstOrDefault()?.VideoQualityLabel ?? string.Empty;
    public bool HasResolutionBadge => !string.IsNullOrWhiteSpace(ResolutionBadge);

    public string AudioBadge
    {
        get
        {
            var ver = Item.MediaVersions.FirstOrDefault();
            if (ver is null) return string.Empty;
            var best = ver.AudioStreams.FirstOrDefault(s => s.IsDolbyAtmos)
                    ?? ver.AudioStreams.FirstOrDefault(s => s.Selected)
                    ?? ver.AudioStreams.FirstOrDefault();
            return best?.ShortBadge ?? string.Empty;
        }
    }
    public bool HasAudioBadge => !string.IsNullOrWhiteSpace(AudioBadge);

    public string RatingText
    {
        get
        {
            var r = Item.AudienceRating ?? Item.Rating;
            return r.HasValue && r.Value > 0 ? $"★ {r.Value:0.0}" : string.Empty;
        }
    }
    public bool HasRating => !string.IsNullOrWhiteSpace(RatingText);

    public string ProgressLabel => Item.ViewOffsetMs > 0
        ? $"Resume {PlexMediaItem.FormatTime(Item.ViewOffsetMs)}"
        : (Item.IsWatched ? "Watched" : string.Empty);

    public double ProgressPercent =>
        Item.DurationMs > 0 && Item.ViewOffsetMs > 0
            ? Math.Clamp((double)Item.ViewOffsetMs / Item.DurationMs * 100.0, 0, 100)
            : 0;

    public async Task EnsurePosterLoadedAsync(PlexLibraryService libraryService, bool widescreen = false)
    {
        if (_imageRequested || string.IsNullOrWhiteSpace(Item.ThumbPath))
        {
            return;
        }
        _imageRequested = true;

        var width = widescreen ? 320 : 260;
        var height = widescreen ? 180 : 390;
        var bytes = await libraryService.DownloadArtworkBytesAsync(Item.Server, Item.ThumbPath, width, height);
        if (bytes is null || bytes.Length == 0)
        {
            return;
        }

        try
        {
            var bmp = await Task.Run(() =>
            {
                using var ms = new MemoryStream(bytes);
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = ms;
                image.EndInit();
                image.Freeze();
                return image;
            });
            PosterImage = bmp;
        }
        catch
        {
            // Ignore malformed poster images.
        }
    }

    public override string ToString() => AccessibleName;
}
