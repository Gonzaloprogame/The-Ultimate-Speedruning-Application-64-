using System.Runtime.Versioning;
using Tusa64.AutoStop.Engine;
using Tusa64.Core.Logging;
using Tusa64.LiveSplit;
using Tusa64.Profiles;
using Tusa64.Project64;

namespace Tusa64.Services;

/// <summary>Launches the configured tools and runs the AutoStop engine for the active profile.</summary>
public sealed class SessionService : IAsyncDisposable
{
    private readonly AppHost _host;
    private readonly ILogger _log;
    private AutoStopEngine? _engine;

    public SessionService(AppHost host)
    {
        _host = host;
        _log = host.Logger.ForCategory("Session");
    }

    public AutoStopEngine? Engine => _engine;
    public event Action<EngineSnapshot>? EngineStatusChanged;
    public event Action<FinishEvent>? RunFinished;

    [SupportedOSPlatform("windows")]
    public async Task StartAutoStopAsync(SpeedrunProfile profile, bool dryRun = false)
    {
        await StopAutoStopAsync().ConfigureAwait(false);
        var game = _host.Games.Find(profile.GameId) ?? throw new InvalidOperationException("Juego desconocido");
        var module = _host.Detectors.Find(game.ModuleId) ?? throw new InvalidOperationException("Sin módulo AutoStop");
        var detector = module.CreateDetector(profile.CategoryId, profile.VersionId);
        var source = new EmulatorRdramSource(module, _host.Settings.EmulatorProcessNames, _host.Logger);
        var options = new AutoStopOptions
        {
            PollInterval = TimeSpan.FromMilliseconds(Math.Clamp(profile.AutoStop.PollIntervalMs, 5, 200)),
            ConfirmSamples = Math.Clamp(profile.AutoStop.ConfirmSamples, 1, 30),
            RequireRunningTimer = profile.AutoStop.RequireRunningTimer,
            DryRun = dryRun,
        };
        _engine = new AutoStopEngine(detector, source, new LiveSplitTimerAdapter(_host.LiveSplit), options, _host.Logger);
        _engine.SnapshotChanged += s => EngineStatusChanged?.Invoke(s);
        _engine.Finished += f => RunFinished?.Invoke(f);
        _engine.Start();
    }

    public async Task StopAutoStopAsync()
    {
        if (_engine is null) return;
        await _engine.StopAsync().ConfigureAwait(false);
        _engine = null;
    }

    /// <summary>Open LiveSplit (with splits/layout) and Project64 (with the ROM) if they are not running yet.</summary>
    public void LaunchTools(ConfigurationPlan plan)
    {
        if (plan.LiveSplitInstall is { } ls && !LiveSplitInstallation.IsRunning() && plan.Profile.LiveSplit.LaunchWithProfile)
        {
            LiveSplitInstallation.Launch(ls, File.Exists(plan.SplitsPath) ? plan.SplitsPath : null,
                string.IsNullOrEmpty(plan.LayoutPath) ? null : plan.LayoutPath);
            _log.Info("LiveSplit launched");
        }
        if (plan.Project64 is { } pj && !Project64Installation.IsRunning())
        {
            Project64Installation.Launch(pj, string.IsNullOrEmpty(plan.Profile.Project64.RomPath) ? null : plan.Profile.Project64.RomPath);
            _log.Info("Project64 launched");
        }
    }

    public async ValueTask DisposeAsync() => await StopAutoStopAsync().ConfigureAwait(false);
}
