using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AccessiblePlex.Models;
using AccessiblePlex.Services.Audio;
using AccessiblePlex.Services.Security;

namespace AccessiblePlex.ViewModels;

public sealed partial class ShareableLibraryVm : ObservableObject
{
    public int SectionId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Type { get; init; } = string.Empty;

    [ObservableProperty]
    private bool _isSelected = true;

    public string DisplayLabel => $"{Title} ({Type})";
}

public sealed partial class InvitesViewModel : ObservableObject
{
    private readonly App _app;
    private readonly IReadOnlyList<PlexServer> _knownServers;
    private bool _initializing;

    public event Action? CloseRequested;

    public bool ServersChanged { get; private set; }

    public ObservableCollection<PlexPendingInvite> ReceivedInvites { get; } = [];
    public ObservableCollection<PlexPendingInvite> OwnedPendingInvites { get; } = [];
    public ObservableCollection<PlexAcceptedShare> AcceptedShares { get; } = [];
    public ObservableCollection<PlexServer> OwnedServers { get; } = [];
    public ObservableCollection<ShareableLibraryVm> SelectedServerLibraries { get; } = [];

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusText = "Loading invites and shared servers...";
    [ObservableProperty] private PlexPendingInvite? _selectedReceivedInvite;
    [ObservableProperty] private PlexPendingInvite? _selectedOwnedPendingInvite;
    [ObservableProperty] private PlexAcceptedShare? _selectedAcceptedShare;
    [ObservableProperty] private PlexServer? _selectedOwnedServer;
    [ObservableProperty] private string _inviteEmail = string.Empty;
    [ObservableProperty] private bool _allowDownloads;
    [ObservableProperty] private bool _allowLiveTv;

    public bool HasOwnedServers => OwnedServers.Count > 0;
    public bool HasReceivedInvites => ReceivedInvites.Count > 0;
    public bool NoReceivedInvites => ReceivedInvites.Count == 0;
    public bool NoOwnedServers => OwnedServers.Count == 0;

    public InvitesViewModel(App app, IReadOnlyList<PlexServer> knownServers)
    {
        _app = app;
        _knownServers = knownServers;
        _initializing = true;

        foreach (var s in knownServers.Where(s => s.Owned))
        {
            OwnedServers.Add(s);
        }
        SelectedOwnedServer = OwnedServers.FirstOrDefault();
        OnPropertyChanged(nameof(HasOwnedServers));
        OnPropertyChanged(nameof(NoOwnedServers));
        _initializing = false;
    }

    partial void OnSelectedOwnedServerChanged(PlexServer? value)
    {
        if (!_initializing)
        {
            _app.EarconService.Play(EarconCue.OptionChanged);
        }
        SelectedServerLibraries.Clear();
        if (value is null) return;
        foreach (var lib in value.Libraries)
        {
            if (int.TryParse(lib.Key, out var secId))
            {
                SelectedServerLibraries.Add(new ShareableLibraryVm
                {
                    SectionId = secId,
                    Title = lib.Title,
                    Type = lib.Type,
                    IsSelected = true
                });
            }
        }
    }

    partial void OnAllowDownloadsChanged(bool value)
    {
        if (!_initializing) _app.EarconService.Play(value ? EarconCue.ToggleOn : EarconCue.ToggleOff);
    }

    partial void OnAllowLiveTvChanged(bool value)
    {
        if (!_initializing) _app.EarconService.Play(value ? EarconCue.ToggleOn : EarconCue.ToggleOff);
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        var creds = _app.CredentialStore.Load();
        if (creds is null || string.IsNullOrWhiteSpace(creds.AuthToken))
        {
            StatusText = "Please sign in with Plex first.";
            return;
        }

        IsBusy = true;
        try
        {
            StatusText = "Checking invites and active shares...";
            var token = creds.AuthToken;

            var receivedTask = _app.InviteService.GetReceivedPendingInvitesAsync(token);
            var ownedPendingTask = _app.InviteService.GetOwnedPendingInvitesAsync(token);
            var acceptedReceivedTask = _app.InviteService.GetAcceptedReceivedSharesAsync(token);
            var acceptedOwnedTask = _app.InviteService.GetAcceptedOwnedSharesAsync(token);

            await Task.WhenAll(receivedTask, ownedPendingTask, acceptedReceivedTask, acceptedOwnedTask);

            ReceivedInvites.Clear();
            foreach (var inv in receivedTask.Result) ReceivedInvites.Add(inv);
            SelectedReceivedInvite = ReceivedInvites.FirstOrDefault();

            OwnedPendingInvites.Clear();
            foreach (var inv in ownedPendingTask.Result) OwnedPendingInvites.Add(inv);
            SelectedOwnedPendingInvite = OwnedPendingInvites.FirstOrDefault();

            AcceptedShares.Clear();
            foreach (var s in acceptedOwnedTask.Result) AcceptedShares.Add(s);
            foreach (var s in acceptedReceivedTask.Result) AcceptedShares.Add(s);
            SelectedAcceptedShare = AcceptedShares.FirstOrDefault();

            OnPropertyChanged(nameof(HasReceivedInvites));
            OnPropertyChanged(nameof(NoReceivedInvites));

            StatusText = ReceivedInvites.Count > 0
                ? $"Found {ReceivedInvites.Count} incoming pending invite(s), {OwnedPendingInvites.Count} sent pending, and {AcceptedShares.Count} active share(s)."
                : $"No pending incoming invites. {OwnedPendingInvites.Count} sent pending, {AcceptedShares.Count} active share(s).";

            _app.AnnouncementService.Announce(StatusText,
                ReceivedInvites.Count > 0 ? EarconCue.SkipMarkerAvailable : EarconCue.OptionChanged);
        }
        catch (Exception ex)
        {
            StatusText = $"Failed to load invites: {SecureCredentialStore.RedactSensitiveText(ex.Message)}";
            _app.AnnouncementService.Announce(StatusText, EarconCue.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task AcceptSelectedInviteAsync()
    {
        var inv = SelectedReceivedInvite;
        var creds = _app.CredentialStore.Load();
        if (inv is null || creds is null || string.IsNullOrWhiteSpace(creds.AuthToken)) return;

        IsBusy = true;
        try
        {
            var ok = await _app.InviteService.AcceptInviteAsync(creds.AuthToken, inv.SharedServerId);
            if (ok)
            {
                ServersChanged = true;
                StatusText = $"Accepted invite for {inv.ServerName} from {inv.OwnerName}. Servers will refresh when you close this window.";
                _app.AnnouncementService.Announce(StatusText, EarconCue.SignedIn);
                await RefreshAsync();
            }
            else
            {
                StatusText = $"Could not accept invite for {inv.ServerName}.";
                _app.AnnouncementService.Announce(StatusText, EarconCue.Error);
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Error accepting invite: {SecureCredentialStore.RedactSensitiveText(ex.Message)}";
            _app.AnnouncementService.Announce(StatusText, EarconCue.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task DeclineSelectedInviteAsync()
    {
        var inv = SelectedReceivedInvite;
        var creds = _app.CredentialStore.Load();
        if (inv is null || creds is null || string.IsNullOrWhiteSpace(creds.AuthToken)) return;

        IsBusy = true;
        try
        {
            var ok = await _app.InviteService.DeclineOrCancelInviteAsync(creds.AuthToken, inv.SharedServerId);
            if (ok)
            {
                StatusText = $"Declined invite for {inv.ServerName}.";
                _app.AnnouncementService.Announce(StatusText, EarconCue.ToggleOff);
                await RefreshAsync();
            }
            else
            {
                StatusText = $"Could not decline invite for {inv.ServerName}.";
                _app.AnnouncementService.Announce(StatusText, EarconCue.Error);
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Error declining invite: {SecureCredentialStore.RedactSensitiveText(ex.Message)}";
            _app.AnnouncementService.Announce(StatusText, EarconCue.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task SendInviteAsync()
    {
        var creds = _app.CredentialStore.Load();
        if (creds is null || string.IsNullOrWhiteSpace(creds.AuthToken)) return;

        if (SelectedOwnedServer is null)
        {
            StatusText = "You do not have an owned Plex server connected to share.";
            _app.AnnouncementService.Announce(StatusText, EarconCue.Error);
            return;
        }

        if (string.IsNullOrWhiteSpace(InviteEmail))
        {
            StatusText = "Enter your friend's Plex email or username first.";
            _app.AnnouncementService.Announce(StatusText, EarconCue.Error);
            return;
        }

        var selectedIds = SelectedServerLibraries
            .Where(l => l.IsSelected)
            .Select(l => l.SectionId)
            .ToList();

        IsBusy = true;
        try
        {
            var (success, message) = await _app.InviteService.SendServerInviteAsync(
                creds.AuthToken,
                SelectedOwnedServer.ClientIdentifier,
                InviteEmail.Trim(),
                selectedIds,
                AllowDownloads,
                AllowLiveTv);

            StatusText = message;
            _app.AnnouncementService.Announce(message, success ? EarconCue.SignedIn : EarconCue.Error);
            if (success)
            {
                InviteEmail = string.Empty;
                await RefreshAsync();
            }
        }
        catch (Exception ex)
        {
            StatusText = $"Error sending invite: {SecureCredentialStore.RedactSensitiveText(ex.Message)}";
            _app.AnnouncementService.Announce(StatusText, EarconCue.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task CancelSentInviteAsync()
    {
        var inv = SelectedOwnedPendingInvite;
        var creds = _app.CredentialStore.Load();
        if (inv is null || creds is null || string.IsNullOrWhiteSpace(creds.AuthToken)) return;

        IsBusy = true;
        try
        {
            var ok = await _app.InviteService.DeclineOrCancelInviteAsync(creds.AuthToken, inv.SharedServerId);
            if (ok)
            {
                StatusText = $"Canceled pending invite to {inv.InvitedName} for {inv.ServerName}.";
                _app.AnnouncementService.Announce(StatusText, EarconCue.ToggleOff);
                await RefreshAsync();
            }
            else
            {
                StatusText = "Could not cancel invite.";
                _app.AnnouncementService.Announce(StatusText, EarconCue.Error);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public async Task RemoveAcceptedShareAsync()
    {
        var share = SelectedAcceptedShare;
        var creds = _app.CredentialStore.Load();
        if (share is null || creds is null || string.IsNullOrWhiteSpace(creds.AuthToken)) return;

        IsBusy = true;
        try
        {
            var ok = await _app.InviteService.DeclineOrCancelInviteAsync(creds.AuthToken, share.SharedServerId);
            if (ok)
            {
                ServersChanged = true;
                StatusText = $"Removed share for {share.ServerName} ({share.PartnerName}).";
                _app.AnnouncementService.Announce(StatusText, EarconCue.ToggleOff);
                await RefreshAsync();
            }
            else
            {
                StatusText = "Could not remove share.";
                _app.AnnouncementService.Announce(StatusText, EarconCue.Error);
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke();
}
