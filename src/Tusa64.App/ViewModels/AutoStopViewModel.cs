using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tusa64.AutoStop.Engine;
using Tusa64.AutoStop.Simulation;
using Tusa64.Core.Logging;
using Tusa64.Games.SuperMario64;
using Tusa64.LiveSplit;
using Tusa64.Project64;
using Tusa64.Services;

namespace Tusa64.App.ViewModels;

public sealed record ScenarioItem(string Name, string Description, string File, SimulationScenario Scenario)
{
    public string Display => $"{Name}  [{Scenario.GameId}/{Scenario.CategoryId}/{Scenario.VersionId}]";
}

public sealed record EngineEvent(DateTime Time, string Status, string Detail);

public sealed record SelfTestStepItem(string Icon, string Title, string Detail);

public sealed partial class AutoStopViewModel : PageViewModel
{
    public AutoStopViewModel(AppState state) : base(state)
    {
        state.Session.EngineStatusChanged += s => state.Dispatcher.BeginInvoke(() => OnSnapshot(s));
        state.Session.RunFinished += f => state.Dispatcher.BeginInvoke(() =>
            Events.Insert(0, new EngineEvent(DateTime.Now, f.TimerStopped ? "FIN — timer detenido" : "FIN — " + f.Outcome, f.Detail)));
    }

    public override string Title => "AutoStop";

    public ObservableCollection<ScenarioItem> Scenarios { get; } = new();
    public ObservableCollection<string> Trace { get; } = new();
    public ObservableCollection<EngineEvent> Events { get; } = new();

    [ObservableProperty] private string status = "Detenido";
    [ObservableProperty] private string detail = "";
    [ObservableProperty] private string detectorInfo = "";
    [ObservableProperty] private bool running;
    [ObservableProperty] private bool dryRun;
    [ObservableProperty] private int confirmSamples = 2;
    [ObservableProperty] private int pollIntervalMs = 16;
    [ObservableProperty] private bool requireRunningTimer = true;
    [ObservableProperty] private bool enabledInProfile = true;
    [ObservableProperty] private ScenarioItem? selectedScenario;
    [ObservableProperty] private string simulationResult = "";
    [ObservableProperty] private bool busy;
    [ObservableProperty] private bool selfTestBusy;
    [ObservableProperty] private string selfTestResult = "";
    [ObservableProperty] private string selfTestTarget = "";
    public ObservableCollection<SelfTestStepItem> SelfTestSteps { get; } = new();

    // "Comprobar con mi partida" (LiveGameReader).
    private LiveGameReader? _reader;
    private LiveReading? _lastReading;
    [ObservableProperty] private bool liveRunning;
    [ObservableProperty] private string liveStatus = "Detenido.";
    [ObservableProperty] private string liveVersion = "—";
    [ObservableProperty] private string liveLevel = "—";
    [ObservableProperty] private string liveStars = "—";
    [ObservableProperty] private string liveAction = "—";
    [ObservableProperty] private string liveSummary = "";
    [ObservableProperty] private string liveVerdict = "";
    [ObservableProperty] private bool confirmStars;
    [ObservableProperty] private bool confirmLevels;
    [ObservableProperty] private bool confirmActions;

    public const string ConfirmStarsText = "El número de estrellas coincide con el del juego";
    public const string ConfirmLevelsText = "Al entrar en un cuadro o salir del castillo, el nivel cambia al correcto";
    public const string ConfirmActionsText = "La acción cambia al moverte (ACT_IDLE quieto, ACT_JUMP al saltar, ACT_WALKING al andar)";

    public override void OnShown()
    {
        LoadProfileSettings();
        LoadScenarios();
        var pj = FindProject64();
        SelfTestTarget = pj is null ? "Project64: sin elegir (página Project64)." : $"Project64 {pj.DisplayVersion} en {pj.Directory}";
        Running = State.Session.Engine is not null;
        if (State.Session.Engine is { } e) OnSnapshot(e.Snapshot);
    }

    /// <summary>The live reading only runs while this page is open.</summary>
    public override void OnHidden()
    {
        if (LiveRunning) _ = StopLiveAsync();
    }

    private void OnSnapshot(EngineSnapshot s)
    {
        Status = MainViewModel.EngineText(s.Status);
        Detail = $"{s.Detail}  · detector: {s.LastDetectorState} · timer: {s.TimerPhase}";
        Running = State.Session.Engine is not null;
        if (Events.Count == 0 || Events[0].Status != Status)
        {
            Events.Insert(0, new EngineEvent(DateTime.Now, Status, s.Detail));
            while (Events.Count > 200) Events.RemoveAt(Events.Count - 1);
        }
    }

    private void LoadProfileSettings()
    {
        var p = State.ActiveProfile;
        if (p is null) { DetectorInfo = "Sin perfil activo."; return; }
        ConfirmSamples = p.AutoStop.ConfirmSamples;
        PollIntervalMs = p.AutoStop.PollIntervalMs;
        RequireRunningTimer = p.AutoStop.RequireRunningTimer;
        EnabledInProfile = p.AutoStop.Enabled;
        var game = State.Host.Games.Find(p.GameId);
        var module = game is null ? null : State.Host.Detectors.Find(game.ModuleId);
        var cat = module?.Categories.FirstOrDefault(c => c.Id == p.CategoryId);
        DetectorInfo = module is null
            ? "No hay módulo detector para este juego."
            : $"{module.GameName} · módulo v{module.ModuleVersion} · {cat?.Name ?? p.CategoryId} [{p.VersionId}]\nCondición de fin: {cat?.FinishCondition ?? "?"}";
    }

    [RelayCommand]
    private void SaveSettings()
    {
        var p = State.ActiveProfile;
        if (p is null) return;
        State.SaveProfile(p with
        {
            AutoStop = p.AutoStop with
            {
                Enabled = EnabledInProfile,
                ConfirmSamples = Math.Clamp(ConfirmSamples, 1, 30),
                PollIntervalMs = Math.Clamp(PollIntervalMs, 5, 200),
                RequireRunningTimer = RequireRunningTimer,
            },
        });
        State.Notify("Ajustes de AutoStop guardados.", NotifyLevel.Success);
    }

    [RelayCommand]
    private async Task StartAsync()
    {
        var p = State.ActiveProfile;
        if (p is null) { State.Notify("No hay perfil activo.", NotifyLevel.Warning); return; }
        await State.RunSafeAsync("Iniciar AutoStop", async () =>
        {
            Events.Clear();
            await State.Session.StartAutoStopAsync(p, DryRun);
            Running = true;
            State.Notify(DryRun ? "AutoStop en modo simulación: detecta pero no envía nada a LiveSplit." : "AutoStop vigilando.", NotifyLevel.Success);
        });
    }

    [RelayCommand]
    private async Task StopAsync()
    {
        await State.RunSafeAsync("Detener AutoStop", () => State.Session.StopAutoStopAsync());
        Running = false;
        Status = "Detenido";
    }

    [RelayCommand]
    private void Rearm() => State.Session.Engine?.Rearm("manual (usuario)");

    private Project64Install? FindProject64()
    {
        var dir = State.ActiveProfile?.Project64.InstallDirectory;
        return Project64Installation.FromDirectory(string.IsNullOrEmpty(dir) ? State.Host.Settings.Project64Directory : dir);
    }

    /// <summary>"Probar con mi Project64": TUSA64's test ROM in the user's Project64; see <see cref="AutoStopSelfTest"/>.</summary>
    [RelayCommand]
    private async Task RunSelfTestAsync()
    {
        if (!OperatingSystem.IsWindows()) return;
        var pj = FindProject64();
        if (State.Session.Engine is not null)
        {
            State.Notify("Detén la vigilancia de AutoStop antes de la prueba.", NotifyLevel.Warning);
            return;
        }
        if (AutoStopSelfTest.CannotRunReason(pj, Project64Installation.IsRunning()) is { } reason)
        {
            State.Notify(reason, NotifyLevel.Warning);
            return;
        }
        if (LiveSplitInstallation.IsRunning())
        {
            // Its SM64 auto splitter, if any, would also read the test ROM and could start or split a run.
            State.Notify("Cierra LiveSplit durante la prueba: un autosplitter de SM64 también leería la ROM de prueba.", NotifyLevel.Warning);
            return;
        }

        SelfTestBusy = true;
        SelfTestSteps.Clear();
        SelfTestResult = "Probando… (unos 30 s; no cierres la ventana de Project64)";
        var options = new AutoStopOptions
        {
            PollInterval = TimeSpan.FromMilliseconds(Math.Clamp(PollIntervalMs, 5, 200)),
            ConfirmSamples = Math.Clamp(ConfirmSamples, 1, 30),
        };
        var test = new AutoStopSelfTest(State.Host.Backups, State.Host.Registry,
            Path.Combine(State.Host.Paths.Root, "selftest"), State.Log);
        var progress = new Progress<SelfTestStep>(s => SelfTestSteps.Add(new SelfTestStepItem(Icon(s.Status), s.Title, s.Detail)));
        await State.RunSafeAsync("Prueba de AutoStop", async () =>
        {
            var result = await Task.Run(() => test.RunAsync(pj!, options, progress));
            SelfTestResult = (result.Passed ? "✔ " : "✖ ") + result.Summary;
            State.Notify(result.Summary, result.Passed ? NotifyLevel.Success : NotifyLevel.Warning);
        });
        SelfTestBusy = false;

        static string Icon(SelfTestStepStatus s) => s switch
        {
            SelfTestStepStatus.Ok => "✔",
            SelfTestStepStatus.Failed => "✖",
            SelfTestStepStatus.Warning => "⚠",
            _ => "•",
        };
    }

    [RelayCommand]
    private void StartLive()
    {
        if (!OperatingSystem.IsWindows() || LiveRunning) return;
        _reader = new LiveGameReader(State.Host.Settings.EmulatorProcessNames, State.Log);
        _reader.Updated += r => State.Dispatcher.BeginInvoke(() => OnLiveReading(r));
        ConfirmStars = ConfirmLevels = ConfirmActions = false;
        _reader.Start();
        LiveRunning = true;
        LiveStatus = "Buscando SM64 en Project64…";
    }

    [RelayCommand]
    private async Task StopLiveAsync()
    {
        if (_reader is null) return;
        var r = _reader;
        _reader = null;
        await r.StopAsync();
        LiveRunning = false;
        LiveStatus = "Detenido.";
    }

    [RelayCommand]
    private void ResetLive()
    {
        _reader?.ResetCheck();
        ConfirmStars = ConfirmLevels = ConfirmActions = false;
    }

    private void OnLiveReading(LiveReading r)
    {
        if (_reader is null) return;   // stopped meanwhile
        _lastReading = r;
        LiveStatus = r.Status;
        LiveVersion = r.VersionName is null ? "—" : $"{r.VersionName} [{r.VersionId}]";
        if (r.Sample is { } s)
        {
            LiveLevel = $"{Sm64Names.LevelName(s.Level)}  ({Sm64Names.LevelId(s.Level)} = {s.Level})";
            LiveStars = s.Stars.ToString();
            LiveAction = $"{Sm64Names.ActionName(s.Action)}  (0x{s.Action:X8})";
        }
        LiveSummary = $"{r.Samples} lecturas · {r.DistinctActions} acciones distintas · niveles: " +
                      (r.LevelsSeen.Count == 0 ? "—" : string.Join(" → ", r.LevelsSeen));
        LiveVerdict = r.Verdict;
    }

    [RelayCommand]
    private void CopyLiveReport()
    {
        if (_lastReading is null) { State.Notify("Aún no hay lecturas.", NotifyLevel.Warning); return; }
        var pj = FindProject64();
        var text = LiveGameReader.Report(_lastReading, typeof(AutoStopViewModel).Assembly.GetName().Version?.ToString(3) ?? "?",
            pj is null ? null : $"Project64 {pj.DisplayVersion}",
            new[] { (ConfirmStarsText, ConfirmStars), (ConfirmLevelsText, ConfirmLevels), (ConfirmActionsText, ConfirmActions) });
        System.Windows.Clipboard.SetText(text);
        State.Notify("Informe copiado al portapapeles.", NotifyLevel.Success);
    }

    private void LoadScenarios()
    {
        Scenarios.Clear();
        var dirs = new[] { Path.Combine(State.Host.Paths.BundledData, "simulations"), Path.Combine(State.Host.Paths.Root, "simulations") };
        foreach (var dir in dirs.Where(Directory.Exists))
            foreach (var f in Directory.EnumerateFiles(dir, "*.json").OrderBy(x => x))
            {
                try
                {
                    var s = SimulationScenario.Load(f);
                    Scenarios.Add(new ScenarioItem(s.Name, s.Description, f, s));
                }
                catch (Exception ex) { State.Log.Warn($"Invalid scenario {f}: {ex.Message}"); }
            }
        var p = State.ActiveProfile;
        SelectedScenario = Scenarios.FirstOrDefault(s => p is not null && s.Scenario.GameId == p.GameId && s.Scenario.CategoryId == p.CategoryId) ?? Scenarios.FirstOrDefault();
    }

    [RelayCommand]
    private async Task RunSimulationAsync()
    {
        var item = SelectedScenario;
        if (item is null) return;
        Busy = true;
        Trace.Clear();
        await State.RunSafeAsync("Simulación", async () =>
        {
            var s = item.Scenario;
            var game = State.Host.Games.Find(s.GameId);
            var module = State.Host.Detectors.Find(game?.ModuleId ?? s.GameId) ?? throw new InvalidOperationException($"No hay módulo para '{s.GameId}'");
            var detector = module.CreateDetector(s.CategoryId, s.VersionId);
            var lines = new List<string>();
            var result = await Task.Run(() => SimulationRunner.RunAsync(s, detector, LogHub.Null, l => { lock (lines) lines.Add(l); }));
            foreach (var l in result.Trace.Count > 0 ? result.Trace : lines) Trace.Add(l);
            SimulationResult = result.Passed
                ? $"✔ Superada: {result.FinishCommands} orden(es) de fin (esperadas {s.ExpectedFinishCommands})."
                : $"✖ Fallida: {result.FinishCommands} orden(es) de fin (esperadas {s.ExpectedFinishCommands}).";
        });
        Busy = false;
    }

    [RelayCommand]
    private async Task RunAllSimulationsAsync()
    {
        Busy = true;
        int passed = 0, total = 0;
        Trace.Clear();
        await State.RunSafeAsync("Simulaciones", async () =>
        {
            foreach (var item in Scenarios)
            {
                var s = item.Scenario;
                var game = State.Host.Games.Find(s.GameId);
                var module = State.Host.Detectors.Find(game?.ModuleId ?? s.GameId);
                if (module is null) { Trace.Add($"– {s.Name}: sin módulo"); continue; }
                total++;
                var r = await Task.Run(() => SimulationRunner.RunAsync(s, module.CreateDetector(s.CategoryId, s.VersionId), LogHub.Null));
                if (r.Passed) passed++;
                Trace.Add($"{(r.Passed ? "✔" : "✖")} {s.Name}: {r.FinishCommands}/{s.ExpectedFinishCommands}");
            }
        });
        SimulationResult = $"{passed}/{total} simulaciones superadas.";
        Busy = false;
    }
}
