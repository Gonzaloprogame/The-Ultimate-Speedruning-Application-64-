using System.Diagnostics;
using System.Runtime.Versioning;
using Tusa64.AutoStop.Engine;
using Tusa64.Core.Backup;
using Tusa64.Core.Logging;
using Tusa64.Core.Platform;
using Tusa64.Games.SuperMario64;
using Tusa64.Memory.N64;
using Tusa64.Memory.Process;
using Tusa64.Project64;
using Tusa64.Sdk;

namespace Tusa64.Services;

public enum SelfTestStepStatus { Ok, Failed, Warning, Info }

public sealed record SelfTestStep(string Title, SelfTestStepStatus Status, string Detail);

public sealed record SelfTestResult(bool Passed, IReadOnlyList<SelfTestStep> Steps)
{
    public string Summary => Passed
        ? "AutoStop funciona con tu Project64: no se detuvo con 15 estrellas y se detuvo una vez con 16."
        : Steps.LastOrDefault(s => s.Status == SelfTestStepStatus.Failed)?.Detail ?? "La prueba no terminó.";
}

/// <summary>
/// "Probar AutoStop con mi Project64": runs TUSA64's own test ROM (<see cref="Sm64TestRom"/>, scripted mode: no
/// Nintendo code) in the user's Project64 and checks, with the same engine and detector a real run uses, that AutoStop
/// finds the emulator's RAM, ignores a Grand Star grabbed with 15 stars in a 16 Star run and stops once with 16.
///
/// Nothing of the user's is kept changed: before Project64 starts, everything it keeps in the registry
/// (HKCU\Software\N64 Emulation, plus Jabo's plugin settings) and its configuration files are saved as a normal TUSA64
/// backup; afterwards the test Project64 is closed, the backup is restored (new values, keys and files are removed)
/// and the ROM is deleted. If TUSA64 is closed mid-test, that backup stays in "Perfiles y logs" to restore by hand.
/// LiveSplit is never used: the timer is a stand-in, so no real run, PB or split file can be touched.
/// </summary>
public sealed class AutoStopSelfTest
{
    public const string BackupLabel = "Antes de la prueba de AutoStop";
    public static readonly string[] RegistryTrees = { @"Software\N64 Emulation", @"Software\JaboSoft" };
    public static readonly TimeSpan FindRamTimeout = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan CycleTimeout = TimeSpan.FromSeconds(40);

    private readonly BackupService _backups;
    private readonly IUserRegistry _registry;
    private readonly string _workDir;
    private readonly ILogger _log;

    public AutoStopSelfTest(BackupService backups, IUserRegistry registry, string workDir, ILogger log)
    {
        _backups = backups;
        _registry = registry;
        _workDir = workDir;
        _log = log.ForCategory("SelfTest");
    }

    /// <summary>Why the test cannot run right now, or null.</summary>
    public static string? CannotRunReason(Project64Install? install, bool project64Running) =>
        install is null ? "Primero indica tu carpeta de Project64 (página Project64)."
        : !File.Exists(install.ExePath) ? $"No se encuentra {install.ExePath}."
        : project64Running ? "Cierra Project64 antes de la prueba: se abre uno aparte con la ROM de prueba y luego se cierra."
        : null;

    [SupportedOSPlatform("windows")]
    public async Task<SelfTestResult> RunAsync(Project64Install install, AutoStopOptions? options = null,
        IProgress<SelfTestStep>? progress = null, CancellationToken ct = default)
    {
        var steps = new List<SelfTestStep>();
        void Add(string title, SelfTestStepStatus status, string detail)
        {
            var s = new SelfTestStep(title, status, detail);
            steps.Add(s);
            progress?.Report(s);
            var line = $"{title}: {detail}";
            if (status == SelfTestStepStatus.Failed) _log.Warn(line); else _log.Info(line);
        }
        SelfTestResult Fail(string title, string detail) { Add(title, SelfTestStepStatus.Failed, detail); return new SelfTestResult(false, steps); }

        if (CannotRunReason(install, Project64Installation.IsRunning()) is { } reason) return Fail("Antes de empezar", reason);

        var version = Sm64Addresses.US;
        var startUtc = DateTime.UtcNow;
        var guard = Project64FolderGuard.Capture(install.Directory);
        BackupSet backup;
        try
        {
            backup = _backups.Create(BackupLabel, guard.FilesToBackUp, Array.Empty<(string, string)>(), RegistryTrees);
        }
        catch (Exception ex) { return Fail("Copia de seguridad", $"No se pudo guardar la configuración de Project64, así que no se toca nada: {ex.Message}"); }
        Add("Copia de seguridad", SelfTestStepStatus.Ok,
            $"{guard.FilesToBackUp.Count} archivo(s) de configuración y {backup.RegistryTrees.Sum(t => t.ValueCount)} valor(es) del registro guardados.");

        Process? proc = null;
        string? romPath = null;
        try
        {
            if (Project64v16.Applies(install))
            {
                // Only for the test (restored below): emulation must start on its own and keep running while TUSA64 has focus.
                _registry.Set(Project64v16.SubKey, "Start Emulation when rom is opened", RegValue.Dword(1));
                _registry.Set(Project64v16.SubKey, "Pause emulation when window is not active", RegValue.Dword(0));
            }

            Directory.CreateDirectory(_workDir);
            romPath = Path.Combine(_workDir, "tusa64-autostop-selftest.z64");
            File.WriteAllBytes(romPath, Sm64TestRom.Build(version, Sm64TestRomMode.Scripted));
            proc = Project64Installation.Launch(install, romPath);
            if (proc is null) return Fail("Abrir Project64", "Project64.exe no arrancó.");
            Add("Abrir Project64", SelfTestStepStatus.Ok,
                $"Project64 {install.DisplayVersion} abierto con la ROM de prueba de TUSA64 (no es tu ROM ni contiene código de Nintendo).");

            // 1. RAM, found the way AutoStop finds it.
            RdramCandidate? found = null;
            int regions = 0;
            var deadline = DateTime.UtcNow + FindRamTimeout;
            while (found is null)
            {
                ct.ThrowIfCancellationRequested();
                if (proc.HasExited) return Fail("Memoria del emulador", $"Project64 se cerró (código {proc.ExitCode}) antes de ejecutar la ROM de prueba.");
                if (DateTime.UtcNow > deadline)
                    return Fail("Memoria del emulador", "En 60 s no apareció la RAM de la ROM de prueba. ¿Project64 mostró algún aviso o no empezó la emulación? " +
                                                        "Revisa que «Start Emulation when rom is opened» esté marcado.");
                await Task.Delay(500, ct).ConfigureAwait(false);
                proc.Refresh();
                using var mem = new WindowsProcessMemory(proc);
                found = RdramLocator.FindCandidates(mem, r => r.ReadU32(version.TellAddress) == version.TellValue).FirstOrDefault();
                if (found is not null)
                    regions = mem.EnumerateRegions().Count(r => r.BaseAddress >= found.HostAddress && r.BaseAddress < found.HostAddress + (ulong)found.Size);
            }
            Add("Memoria del emulador", SelfTestStepStatus.Ok,
                $"RAM de la N64 encontrada: {found.Size / 0x100000} MB en 0x{found.HostAddress:X}{(regions > 1 ? $", en {regions} regiones" : "")}.");

            // 2. Engine as in a real run, with a stand-in timer.
            using var mem2 = new WindowsProcessMemory(proc);
            var rdram = new ProcessRdram(mem2, found.HostAddress, found.Size);
            var timer = new SelfTestTimer();
            var finishes = new List<(FinishEvent Event, uint Step)>();
            var source = new EmulatorRdramSource(new Sm64Module(), new[] { proc.ProcessName }, _log);
            await using var engine = new AutoStopEngine(new GrandStarDetector(version, Sm64TestRom.ScriptMinStars), source, timer,
                options ?? new AutoStopOptions(), _log);
            uint ReadStep() => rdram.ReadU32(Sm64TestRom.CommandBlock + Sm64TestRom.ScriptStepOffset);
            engine.Finished += e =>
            {
                uint step = 0;
                try { step = ReadStep(); } catch { }
                lock (finishes) finishes.Add((e, step));
            };
            engine.Start();

            deadline = DateTime.UtcNow + TimeSpan.FromSeconds(20);
            while (engine.Snapshot.Status is not (EngineStatus.Monitoring or EngineStatus.Armed or EngineStatus.Confirming or EngineStatus.Finished))
            {
                if (DateTime.UtcNow > deadline) return Fail("AutoStop conectado", $"AutoStop no se conectó: {engine.Snapshot.Status} — {engine.Snapshot.Detail}");
                await Task.Delay(100, ct).ConfigureAwait(false);
            }
            Add("AutoStop conectado", SelfTestStepStatus.Ok, $"El motor de AutoStop lee el juego ({engine.Snapshot.Detail}).");

            // 3. Watch one whole script cycle, from its first step, with the engine re-armed at that moment.
            var judge = new SelfTestJudge();
            uint previous = ReadStep();
            deadline = DateTime.UtcNow + CycleTimeout;
            DateTime? doneAt = null;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (proc.HasExited) return Fail("Recorrido de prueba", "Project64 se cerró durante la prueba.");
                if (DateTime.UtcNow > deadline) return Fail("Recorrido de prueba", judge.TimeoutMessage);
                uint step = ReadStep();
                if (!judge.Started && step == 1 && previous != 1)
                {
                    engine.Rearm("self-test cycle");
                    timer.Reset();
                    lock (finishes) finishes.Clear();
                    judge.Start();
                }
                previous = step;
                if (judge.Started)
                {
                    int count;
                    lock (finishes) count = finishes.Count;
                    var verdict = judge.Observe(step, count);
                    if (verdict == SelfTestVerdict.Failed) return Fail("Recorrido de prueba", judge.FailureMessage!);
                    if (verdict == SelfTestVerdict.Passed)
                    {
                        doneAt ??= DateTime.UtcNow;
                        // The cutscene keeps going for a while: it must still be a single stop.
                        if (DateTime.UtcNow - doneAt > TimeSpan.FromSeconds(1.5)) break;
                    }
                }
                await Task.Delay(10, ct).ConfigureAwait(false);
            }

            (FinishEvent Event, uint Step)[] all;
            lock (finishes) all = finishes.ToArray();
            if (all.Length != 1) return Fail("Grand Star con 16 estrellas", $"AutoStop se detuvo {all.Length} veces; debía ser una.");
            Add("Grand Star con 15 estrellas", SelfTestStepStatus.Ok, "No se detuvo: en 16 Star hacen falta 16 estrellas.");
            Add("Grand Star con 16 estrellas", SelfTestStepStatus.Ok,
                $"Se detuvo una vez ({all[0].Event.Detail}); con LiveSplit habría terminado la run.");
            return new SelfTestResult(true, steps);
        }
        catch (OperationCanceledException) { return Fail("Prueba", "Cancelada."); }
        catch (Exception ex) { return Fail("Prueba", $"Error inesperado: {ex.Message}"); }
        finally
        {
            // Runs before the caller sees the result, which shares this step list.
            Cleanup(proc, romPath, backup, guard, startUtc, steps, progress);
        }
    }

    private void Cleanup(Process? proc, string? romPath, BackupSet backup, Project64FolderGuard guard, DateTime startUtc,
        List<SelfTestStep> steps, IProgress<SelfTestStep>? progress)
    {
        void Add(SelfTestStepStatus status, string detail)
        {
            var s = new SelfTestStep("Dejarlo todo como estaba", status, detail);
            steps.Add(s);
            progress?.Report(s);
            _log.Info(detail);
        }

        try
        {
            if (proc is { HasExited: false })
            {
                // The test's own Project64; killed (not closed) so it does not write its settings on exit.
                proc.Kill();
                proc.WaitForExit(10_000);
            }
        }
        catch (Exception ex) { _log.Warn($"Could not close the test Project64: {ex.Message}"); }
        finally { proc?.Dispose(); }

        try
        {
            var reports = _backups.RestoreWithReport(backup);
            var files = guard.RemoveNewFiles(startUtc);
            var changed = guard.ChangedFilesNotBackedUp();
            var reg = reports.Where(r => !r.NothingChanged).Select(r => r.ToString()).ToList();
            var parts = new List<string>
            {
                "Project64 cerrado.",
                reg.Count == 0 ? "Registro: sin cambios." : $"Registro devuelto a como estaba ({string.Join("; ", reg)}).",
                "Archivos de configuración devueltos a como estaban.",
            };
            if (files.Count > 0) parts.Add($"Borrados {files.Count} archivo(s) que creó la prueba: {string.Join(", ", files.Select(Path.GetFileName))}.");
            _backups.Delete(backup);
            Add(changed.Count == 0 ? SelfTestStepStatus.Ok : SelfTestStepStatus.Warning, string.Join(" ", parts) +
                (changed.Count == 0 ? "" : $" Ojo: cambiaron archivos que no tenían copia: {string.Join(", ", changed)}."));
        }
        catch (Exception ex)
        {
            Add(SelfTestStepStatus.Failed, $"No se pudo restaurar todo automáticamente ({ex.Message}). La copia «{BackupLabel}» está en " +
                                          "Perfiles y logs ▸ Copias de seguridad: restáurala desde allí.");
        }
        try { if (romPath is not null && File.Exists(romPath)) File.Delete(romPath); }
        catch (Exception ex) { _log.Warn($"Could not delete the test ROM: {ex.Message}"); }
    }

    /// <summary>A timer that is always "running" until AutoStop ends it. Never talks to LiveSplit.</summary>
    private sealed class SelfTestTimer : ITimerController
    {
        private volatile bool _ended;
        public void Reset() => _ended = false;
        public Task<TimerPhase> GetPhaseAsync(CancellationToken ct) => Task.FromResult(_ended ? TimerPhase.Ended : TimerPhase.Running);
        public Task<bool> FinishRunAsync(CancellationToken ct)
        {
            _ended = true;
            return Task.FromResult(true);
        }
    }
}

public enum SelfTestVerdict { Pending, Passed, Failed }

/// <summary>
/// Judges one cycle of the scripted test ROM (see <see cref="Sm64TestRom.Script"/>) from the step it is on and how
/// many times AutoStop has stopped since the cycle began: no stop before step 5 (step 3 is the 15 star Grand Star),
/// then a stop during step 5 (16 stars).
/// </summary>
public sealed class SelfTestJudge
{
    private uint _lastStep;
    private bool _sawFifteenStarGrab;

    public bool Started { get; private set; }
    public string? FailureMessage { get; private set; }

    public string TimeoutMessage => !Started
        ? "La ROM de prueba no avanzaba. ¿La emulación está en pausa?"
        : _lastStep < 5
            ? $"La ROM de prueba se quedó en el paso {_lastStep} de 5. ¿La emulación está en pausa?"
            : "Con 16 estrellas AutoStop no se detuvo.";

    public void Start()
    {
        Started = true;
        _lastStep = 1;
    }

    public SelfTestVerdict Observe(uint step, int finishes)
    {
        if (FailureMessage is not null) return SelfTestVerdict.Failed;
        if (step == 3) _sawFifteenStarGrab = true;
        bool wrapped = step < _lastStep;   // back to step 1: the cycle is over
        if (!wrapped) _lastStep = step;

        if (finishes > 0 && _lastStep < 5)
            return Failed(_sawFifteenStarGrab
                ? "AutoStop se detuvo con la Grand Star de 15 estrellas: en 16 Star no debía."
                : $"AutoStop se detuvo en el paso {_lastStep}, sin Grand Star.");
        if (finishes > 0) return _sawFifteenStarGrab ? SelfTestVerdict.Passed : Failed("La ROM de prueba se saltó el paso de 15 estrellas.");
        if (wrapped) return Failed("Con 16 estrellas AutoStop no se detuvo.");
        return SelfTestVerdict.Pending;
    }

    private SelfTestVerdict Failed(string message)
    {
        FailureMessage = message;
        return SelfTestVerdict.Failed;
    }
}

/// <summary>
/// The files of a Project64 folder before the test: the configuration files to back up (ROM database, notes, cheats,
/// ROM browser cache, Config\, plugin .ini/.cfg) and the full file list, to delete files the test creates.
/// </summary>
public sealed class Project64FolderGuard
{
    private static readonly string[] ConfigExtensions = { ".rdb", ".rdx", ".rdn", ".cht", ".cache", ".cfg", ".ini" };
    private readonly string _dir;
    private readonly Dictionary<string, DateTime> _before;   // file -> last write time when captured

    private Project64FolderGuard(string dir, Dictionary<string, DateTime> before, IReadOnlyList<string> backUp)
    {
        _dir = dir;
        _before = before;
        FilesToBackUp = backUp;
    }

    public IReadOnlyList<string> FilesToBackUp { get; }

    public static Project64FolderGuard Capture(string directory)
    {
        var dir = Path.GetFullPath(directory);
        var all = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).ToList();
        var backUp = all.Where(f =>
        {
            var rel = Path.GetRelativePath(dir, f);
            var ext = Path.GetExtension(f).ToLowerInvariant();
            bool topLevel = !rel.Contains(Path.DirectorySeparatorChar);
            bool inConfig = rel.StartsWith("Config" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            bool inPlugin = rel.StartsWith("Plugin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            return inConfig || ((topLevel || inPlugin) && ConfigExtensions.Contains(ext));
        }).ToList();
        var before = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in all) before[f] = File.GetLastWriteTimeUtc(f);
        return new Project64FolderGuard(dir, before, backUp);
    }

    /// <summary>Delete files that appeared during the test (created after <paramref name="startUtc"/>).</summary>
    public IReadOnlyList<string> RemoveNewFiles(DateTime startUtc)
    {
        var removed = new List<string>();
        foreach (var f in Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories).ToList())
        {
            if (_before.ContainsKey(f) || File.GetCreationTimeUtc(f) < startUtc.AddSeconds(-2)) continue;
            File.Delete(f);
            removed.Add(f);
        }
        return removed;
    }

    /// <summary>Files that existed, had no backup and were written since the capture (reported, never touched).</summary>
    public IReadOnlyList<string> ChangedFilesNotBackedUp()
    {
        var backedUp = new HashSet<string>(FilesToBackUp, StringComparer.OrdinalIgnoreCase);
        return _before.Where(e => !backedUp.Contains(e.Key) && File.Exists(e.Key) && File.GetLastWriteTimeUtc(e.Key) != e.Value)
            .Select(e => Path.GetRelativePath(_dir, e.Key)).ToList();
    }
}
