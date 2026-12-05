using Tusa64.AutoStop.Modules;
using Tusa64.Core.Backup;
using Tusa64.Core.IO;
using Tusa64.Core.Json;
using Tusa64.Core.Logging;
using Tusa64.Core.Platform;
using Tusa64.Games.SuperMario64;
using Tusa64.Input.Sdl;
using Tusa64.Installer;
using Tusa64.LiveSplit;
using Tusa64.Profiles;

namespace Tusa64.Services;

/// <summary>Composition root shared by the WPF app and the tests.</summary>
public sealed class AppHost : IAsyncDisposable
{
    public AppHost(AppPaths paths, LogHub? log = null, IUserRegistry? registry = null)
    {
        Paths = paths;
        Registry = registry ?? UserRegistry.CreateDefault();
        Log = log ?? new LogHub();
        MemoryLog = new MemoryLogSink();
        Log.AddSink(MemoryLog);
        try { Log.AddSink(new FileLogSink(paths.Logs)); } catch { }
        var logger = (ILogger)Log;

        Backups = new BackupService(paths.Backups, logger, Registry);
        Settings = JsonDefaults.Load<AppSettings>(paths.SettingsFile) ?? new AppSettings();

        Games = new GameLibrary(logger);
        Games.Load(Path.Combine(paths.BundledData, "games"), paths.UserGames);

        Detectors = new DetectorRegistry(logger);
        Detectors.Register(new Sm64Module(), "built-in");
        Detectors.LoadFromDirectory(paths.Modules);

        Profiles = new ProfileStore(paths.Profiles, logger);
        ControllerDb = SdlMappingDatabase.Load(
            Path.Combine(paths.BundledData, "controllers", "gamecontrollerdb.txt"),
            Path.Combine(paths.Root, "gamecontrollerdb.txt"));
        Layouts = new LayoutLibrary(paths.Layouts);
        Sources = SourceManifest.Load(Path.Combine(paths.BundledData, "sources.json"));
        Http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        Installer = new InstallService(Http, paths.Downloads, logger);
        Updates = new UpdateService(Http, paths.Downloads, logger);
        LiveSplit = new LiveSplitClient(logger);
        Logger = logger;
    }

    public AppPaths Paths { get; }
    public LogHub Log { get; }
    public ILogger Logger { get; }
    public MemoryLogSink MemoryLog { get; }
    public BackupService Backups { get; }
    /// <summary>HKEY_CURRENT_USER (Project64 1.6 keeps its settings there).</summary>
    public IUserRegistry Registry { get; }
    public AppSettings Settings { get; private set; }
    public GameLibrary Games { get; }
    public DetectorRegistry Detectors { get; }
    public ProfileStore Profiles { get; }
    public SdlMappingDatabase ControllerDb { get; }
    public LayoutLibrary Layouts { get; }
    public SourceManifest Sources { get; }
    public HttpClient Http { get; }
    public InstallService Installer { get; }
    public UpdateService Updates { get; }
    public LiveSplitClient LiveSplit { get; }

    public void SaveSettings(AppSettings settings)
    {
        Settings = settings;
        JsonDefaults.Save(Paths.SettingsFile, settings);
    }

    public async ValueTask DisposeAsync()
    {
        await LiveSplit.DisposeAsync().ConfigureAwait(false);
        Http.Dispose();
    }
}
