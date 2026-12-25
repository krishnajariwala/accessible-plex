using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using AccessiblePlex.Services;
using AccessiblePlex.Services.Ai;
using AccessiblePlex.Services.Audio;
using AccessiblePlex.Services.Playback;
using AccessiblePlex.Services.Plex;
using AccessiblePlex.Services.Security;
using AccessiblePlex.Services.Updates;
using AccessiblePlex.Views;

namespace AccessiblePlex;

public partial class App : Application
{
    public SettingsService SettingsService { get; private set; } = null!;
    public SecureCredentialStore CredentialStore { get; private set; } = null!;
    public EarconService EarconService { get; private set; } = null!;
    public AudioDeviceService AudioDeviceService { get; private set; } = null!;
    public AnnouncementService AnnouncementService { get; private set; } = null!;
    public PiperTtsService PiperTtsService { get; private set; } = null!;
    public ExternalAdService ExternalAdService { get; private set; } = null!;
    public LocalAiServerService LocalAiServerService { get; private set; } = null!;
    public AiVisionService AiVisionService { get; private set; } = null!;
    public AudioDescriptionEngine AdEngine { get; private set; } = null!;
    public AppUpdateService UpdateService { get; private set; } = null!;
    public HttpClient HttpClient { get; private set; } = null!;
    public PlexAuthService AuthService { get; private set; } = null!;
    public PlexServerService ServerService { get; private set; } = null!;
    public PlexInviteService InviteService { get; private set; } = null!;
    public PlexLibraryService LibraryService { get; private set; } = null!;
    public PlexTimelineService TimelineService { get; private set; } = null!;
    public MpvPlayerService PlayerService { get; private set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        ShutdownMode = ShutdownMode.OnMainWindowClose;

        SettingsService = new SettingsService();
        CredentialStore = new SecureCredentialStore();
        EarconService = new EarconService(SettingsService);
        AudioDeviceService = new AudioDeviceService();
        AnnouncementService = new AnnouncementService(SettingsService, EarconService);
        PiperTtsService = new PiperTtsService(SettingsService);
        ExternalAdService = new ExternalAdService();
        HttpClient = PlexHttpClientFactory.CreateClient();
        LocalAiServerService = new LocalAiServerService(PlexHttpClientFactory.CreateClient(TimeSpan.FromMinutes(3)));
        AiVisionService = new AiVisionService(PlexHttpClientFactory.CreateClient(TimeSpan.FromSeconds(45)), SettingsService, CredentialStore, LocalAiServerService);
        AuthService = new PlexAuthService(HttpClient, SettingsService);
        ServerService = new PlexServerService(HttpClient, SettingsService);
        InviteService = new PlexInviteService(HttpClient, SettingsService);
        LibraryService = new PlexLibraryService(HttpClient, SettingsService);
        TimelineService = new PlexTimelineService(HttpClient, SettingsService);
        PlayerService = new MpvPlayerService(SettingsService, TimelineService, EarconService, AnnouncementService);
        AdEngine = new AudioDescriptionEngine(SettingsService, PlayerService, AiVisionService, PiperTtsService, ExternalAdService, EarconService, AnnouncementService);
        UpdateService = new AppUpdateService(PlexHttpClientFactory.CreateClient(TimeSpan.FromMinutes(10)), SettingsService);

        var mainWindow = new MainWindow(this);
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteCrashLog("DispatcherUnhandledException", e.Exception);
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        WriteCrashLog("DomainUnhandledException", e.ExceptionObject as Exception);
    }

    private static void WriteCrashLog(string source, Exception? ex)
    {
        try
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "AccessiblePlex");
            Directory.CreateDirectory(dir);
            var logPath = Path.Combine(dir, "crash.log");
            var safeText = SecureCredentialStore.RedactSensitiveText(ex?.ToString() ?? "Unknown exception");
            File.AppendAllText(logPath, $"[{DateTimeOffset.Now:O}] {source}\r\n{safeText}\r\n\r\n");
        }
        catch
        {
            // Never throw while logging a crash.
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        AdEngine.Dispose();
        PiperTtsService.Dispose();
        ExternalAdService.Dispose();
        await LocalAiServerService.DisposeAsync();
        AnnouncementService.Dispose();
        await PlayerService.DisposeAsync();
        HttpClient.Dispose();
        base.OnExit(e);
    }
}
