using Tusa64.AutoStop.Simulation;
using Tusa64.Core;
using Tusa64.Core.Config;
using Tusa64.Core.Logging;
using Tusa64.Input.Model;
using Tusa64.LiveSplit;
using Tusa64.Memory.N64;
using Tusa64.Profiles;
using Tusa64.Project64;
using Tusa64.Sdk;

namespace Tusa64.Services;

/// <summary>Environment access, abstracted so Configure Everything can be tested without Windows.</summary>
public interface ISystemProbe
{
    Project64Install? FindProject64(string? preferredDirectory);
    LiveSplitInstall? FindLiveSplit(string? preferredDirectory);
    bool IsProject64Running();
    bool IsLiveSplitRunning();
}

public sealed class SystemProbe : ISystemProbe
{
    public Project64Install? FindProject64(string? dir) =>
        Project64Installation.FromDirectory(dir) ?? (string.IsNullOrEmpty(dir) ? Project64Installation.Detect().FirstOrDefault() : null);
    public LiveSplitInstall? FindLiveSplit(string? dir) =>
        LiveSplitInstallation.FromDirectory(dir) ?? (string.IsNullOrEmpty(dir) ? LiveSplitInstallation.Detect() : null);
    public bool IsProject64Running() => Project64Installation.IsRunning();
    public bool IsLiveSplitRunning() => LiveSplitInstallation.IsRunning();
}

/// <summary>One file that TUSA64 will modify, with a human-readable preview of each change.</summary>
public sealed record PlannedFileChange(string FilePath, string Description, IReadOnlyList<string> Preview, Action Apply);

public sealed class ConfigurationPlan
{
    public required SpeedrunProfile Profile { get; init; }
    public GameDefinition? Game { get; init; }
    public List<CheckResult> Checks { get; } = new();
    public List<PlannedFileChange> FileChanges { get; } = new();
    public Project64Install? Project64 { get; set; }
    public LiveSplitInstall? LiveSplitInstall { get; set; }
    public IDetectorModule? Module { get; set; }
    public string SplitsPath { get; set; } = "";
    public string LayoutPath { get; set; } = "";
    public bool HasErrors => Checks.Any(c => c.Status == CheckStatus.Error);
}

public sealed record ConfigurationOutcome(bool Ready, IReadOnlyList<CheckResult> Checks, string? BackupId);

/// <summary>
/// "Configure Everything": from a profile (game + category + controller) prepare Project64, controls,
/// LiveSplit and AutoStop, verify everything, and report whether the user can start playing.
/// Two phases: <see cref="PlanAsync"/> (read-only, produces checks and a preview of every change) and
/// <see cref="ApplyAsync"/> (backs up every touched file, applies, then verifies again).
/// </summary>
public sealed class ConfigureEverythingService
{
    private readonly AppHost _host;
    private readonly ISystemProbe _probe;
    private readonly ILogger _log;

    public ConfigureEverythingService(AppHost host, ISystemProbe probe)
    {
        _host = host;
        _probe = probe;
        _log = host.Logger.ForCategory("Configure");
    }

    public Task<ConfigurationPlan> PlanAsync(SpeedrunProfile profile, CancellationToken ct = default) => Task.Run(() => Plan(profile), ct);

    public ConfigurationPlan Plan(SpeedrunProfile profile)
    {
        var game = _host.Games.Find(profile.GameId);
        var plan = new ConfigurationPlan { Profile = profile, Game = game };
        var checks = plan.Checks;

        // 1. Profile.
        var problems = profile.Validate(_host.Games).ToList();
        foreach (var p in problems) checks.Add(CheckResult.Fail("Perfil", p));
        if (game is null) return plan;
        var category = game.Categories.FirstOrDefault(c => c.Id == profile.CategoryId);

        // 2. AutoStop module.
        plan.Module = _host.Detectors.Find(game.ModuleId);
        if (plan.Module is null)
            checks.Add(CheckResult.Fail("AutoStop", $"No hay módulo detector para '{game.ModuleId}'"));
        else
        {
            try
            {
                var detector = plan.Module.CreateDetector(profile.CategoryId, profile.VersionId);
                var blank = detector.Poll(new BufferRdram());
                checks.Add(blank.State == DetectorState.Finished
                    ? CheckResult.Fail("AutoStop", "El detector da positivo con memoria vacía (falso positivo)")
                    : CheckResult.Ok("AutoStop", $"Detector {plan.Module.GameId} v{plan.Module.ModuleVersion} listo para {category?.Name} [{profile.VersionId}]"));
            }
            catch (Exception ex) { checks.Add(CheckResult.Fail("AutoStop", ex.Message)); }
        }

        PlanProject64(plan);
        PlanLiveSplit(plan, game, category);
        return plan;
    }

    private void PlanProject64(ConfigurationPlan plan)
    {
        var profile = plan.Profile;
        var checks = plan.Checks;
        var dir = string.IsNullOrEmpty(profile.Project64.InstallDirectory) ? _host.Settings.Project64Directory : profile.Project64.InstallDirectory;
        var pj = _probe.FindProject64(dir);
        plan.Project64 = pj;
        if (pj is null)
        {
            checks.Add(CheckResult.Fail("Project64", "Project64 no encontrado. Selecciona su carpeta o instálalo desde el asistente."));
            return;
        }
        checks.Add(CheckResult.Ok("Project64", $"Project64 {pj.DisplayVersion} ({pj.Flavor}) en {pj.Directory}"));

        var recommended = plan.Game?.Emulator.Project64Versions ?? new List<string>();
        if (recommended.Count > 0 && pj.Version is not null &&
            !recommended.Any(r => pj.Version.ToString().StartsWith(r, StringComparison.Ordinal)))
            checks.Add(CheckResult.Warn("Project64", $"Versión {pj.DisplayVersion}; el reglamento de {plan.Game!.Name} recomienda: {string.Join(", ", recommended)}. {plan.Game.Emulator.Notes}"));

        // wermi's guide: install outside Program Files, otherwise legacy writes are redirected to VirtualStore.
        if (Project64Installation.IsUnderProgramFiles(pj.Directory))
            checks.Add(CheckResult.Warn("Project64", $"Está en {pj.Directory}. La guía oficial pide instalarlo fuera de Program Files (p. ej. C:\\Project64 1.6): Windows redirige sus escrituras a VirtualStore y partidas/ajustes acaban en otra carpeta."));

        // ROM check (read-only).
        if (!string.IsNullOrEmpty(profile.Project64.RomPath))
        {
            try
            {
                var header = RomHeader.Read(profile.Project64.RomPath);
                var region = plan.Game?.Regions.FirstOrDefault(r => r.VersionId == profile.VersionId);
                if (region?.RomCrc1 is { } c1 && region.RomCrc2 is { } c2 && (header.Crc1 != c1 || header.Crc2 != c2))
                    checks.Add(CheckResult.Fail("ROM", $"La ROM ({header.InternalName}, {header.RdbKey}) no corresponde a {plan.Game!.Name} {region.Name}. ROMs modificadas o de otra región invalidan la run."));
                else if (region?.RomMd5 is { Length: > 0 } md5Expected)
                {
                    var md5 = RomHeader.Md5BigEndian(profile.Project64.RomPath);
                    checks.Add(md5.Equals(md5Expected, StringComparison.OrdinalIgnoreCase)
                        ? CheckResult.Ok("ROM", $"{header.InternalName} [{header.RdbKey}] — MD5 {md5} coincide con el volcado limpio de la guía")
                        : CheckResult.Fail("ROM", $"MD5 {md5} distinto del volcado limpio ({md5Expected}): la ROM está modificada o es un mal volcado."));
                }
                else
                    checks.Add(CheckResult.Ok("ROM", $"{header.InternalName} [{header.RdbKey}] ({header.ByteOrder}) — sin modificar"));
            }
            catch (Exception ex) { checks.Add(CheckResult.Fail("ROM", ex.Message)); }
        }
        else checks.Add(CheckResult.Warn("ROM", "No se ha elegido ROM: Project64 se abrirá sin cargar juego."));

        if (!pj.UsesConfigFile)
        {
            checks.Add(CheckResult.Warn("Controles", $"Project64 {pj.DisplayVersion} guarda su configuración en el registro/plugins propios; TUSA64 no la modifica. Configura el mando en el plugin de entrada (TUSA64 sigue gestionando LiveSplit y AutoStop)."));
            return;
        }

        var cfgPath = pj.ConfigPath;
        var ini = IniDocument.Load(cfgPath);
        var cfg = new Project64Config(ini);
        var preview = new List<string>();

        void AddPluginChange(PluginKind kind, string? wanted)
        {
            if (string.IsNullOrEmpty(wanted)) return;
            if (!File.Exists(Project64Config.PluginFile(pj, wanted)))
            {
                checks.Add(CheckResult.Fail("Plugins", $"Plugin no encontrado: {wanted}"));
                return;
            }
            // Compare with the stored value (not Project64's implicit default) so the choice is always explicit in the file.
            if (!string.Equals(ini.Get("Plugin", Project64Config.PluginKey(kind)), wanted, StringComparison.OrdinalIgnoreCase))
            {
                var c = cfg.SetPlugin(kind, wanted, "perfil");
                preview.Add($"[{c.Section}] {c.Key}: {c.OldValue ?? "(vacío)"} → {c.NewValue}");
            }
        }
        AddPluginChange(PluginKind.Graphics, plan.Profile.Project64.GraphicsPlugin);
        AddPluginChange(PluginKind.Audio, plan.Profile.Project64.AudioPlugin);
        AddPluginChange(PluginKind.Rsp, plan.Profile.Project64.RspPlugin);

        foreach (var s in (plan.Game?.Emulator.Project64Settings ?? new()).Concat(profile.Project64.ExtraSettings))
        {
            var old = ini.Get(s.Section, s.Key);
            if (old == s.Value) continue;
            cfg.Set(s.Section, s.Key, s.Value, s.Reason);
            preview.Add($"[{s.Section}] {s.Key}: {old ?? "(vacío)"} → {s.Value}  ({s.Reason})");
        }

        if (profile.Project64.ManageInputPlugin)
        {
            if (!pj.SupportsInputConfiguration)
                checks.Add(CheckResult.Warn("Controles", $"El formato de controles de Project64 {pj.DisplayVersion} no está verificado; TUSA64 solo escribe controles en Project64 3.0.x."));
            else
            {
                AddPluginChange(PluginKind.Controller, @"Input\Project64-Input.dll");
                var ctrlProblems = profile.Controller.Validate().ToList();
                if (ctrlProblems.Count == 0 && profile.Controller.NeedsDevice)
                    checks.Add(CheckResult.Warn("Controles", $"Perfil genérico de {profile.Controller.DeviceName}: conecta el mando y pulsa 'Aplicar a Project64' en Controles. Ahora no se escriben controles."));
                else if (ctrlProblems.Count > 0)
                    foreach (var p in ctrlProblems) checks.Add(CheckResult.Fail("Controles", p));
                else
                {
                    var changes = Pj64InputConfig.Apply(ini, profile.Controller, profile.ControllerPort);
                    preview.AddRange(changes.Select(c => $"[{c.Section}] {c.Key}: {c.OldValue ?? "(vacío)"} → {c.NewValue}"));
                    checks.Add(CheckResult.Ok("Controles", $"Perfil '{profile.Controller.Name}' en el puerto {profile.ControllerPort} ({changes.Count} cambios)"));
                }
            }
        }

        if (preview.Count > 0)
        {
            if (_probe.IsProject64Running())
                checks.Add(CheckResult.Fail("Project64", "Cierra Project64 antes de aplicar cambios (sobrescribe su configuración al salir)."));
            plan.FileChanges.Add(new PlannedFileChange(cfgPath, "Configuración de Project64", preview, () => ini.Save(cfgPath)));
        }
        else checks.Add(CheckResult.Ok("Project64", "La configuración ya está al día; no hay cambios."));
    }

    private void PlanLiveSplit(ConfigurationPlan plan, GameDefinition game, GameCategory? category)
    {
        var profile = plan.Profile;
        var checks = plan.Checks;
        var ls = _probe.FindLiveSplit(_host.Settings.LiveSplitDirectory);
        plan.LiveSplitInstall = ls;
        checks.Add(ls is null
            ? CheckResult.Fail("LiveSplit", "LiveSplit no encontrado. Selecciona su carpeta o instálalo desde el asistente.")
            : CheckResult.Ok("LiveSplit", ls.Version is null ? $"LiveSplit en {ls.Directory}" : $"LiveSplit {ls.Version} en {ls.Directory}"));

        var splits = profile.LiveSplit.SplitsPath;
        if (string.IsNullOrEmpty(splits))
            splits = Path.Combine(_host.Paths.Splits, Sanitize($"{game.Name} - {category?.Name ?? profile.CategoryId}") + ".lss");
        plan.SplitsPath = splits;
        if (File.Exists(splits))
        {
            try
            {
                var s = SplitsFile.Read(splits);
                checks.Add(CheckResult.Ok("Splits", $"{s.GameName} / {s.CategoryName}: {s.Segments.Count} segmento(s)"));
            }
            catch (Exception ex) { checks.Add(CheckResult.Fail("Splits", $"Archivo de splits no válido: {ex.Message}")); }
        }
        else if (profile.LiveSplit.GenerateSplitsIfMissing)
        {
            var segments = profile.LiveSplit.Segments.Count > 0 ? profile.LiveSplit.Segments : category?.Splits ?? new List<string>();
            var layout = profile.LiveSplit.LayoutPath;
            plan.FileChanges.Add(new PlannedFileChange(splits, "Splits de LiveSplit (nuevo)",
                segments.Select(s => "Segmento: " + s).ToList(),
                () => SplitsFile.Save(SplitsFile.Create(game.Name, category?.Name ?? profile.CategoryId, segments,
                    game.Regions.FirstOrDefault(r => r.VersionId == profile.VersionId)?.Name, layout), splits)));
            checks.Add(CheckResult.Ok("Splits", $"Se crearán {segments.Count} segmento(s) en {splits}"));
        }
        else checks.Add(CheckResult.Fail("Splits", $"No existe {splits}"));

        plan.LayoutPath = profile.LiveSplit.LayoutPath;
        if (!string.IsNullOrEmpty(plan.LayoutPath))
            checks.Add(LayoutLibrary.TryRead(plan.LayoutPath) is { } l
                ? CheckResult.Ok("Layout", $"{l.Name}: {l.Components.Count} componente(s)")
                : CheckResult.Fail("Layout", $"Layout no válido o inexistente: {plan.LayoutPath}"));
        else checks.Add(CheckResult.Skip("Layout", "Se usará el layout actual de LiveSplit"));
    }

    public Task<ConfigurationOutcome> ApplyAsync(ConfigurationPlan plan, CancellationToken ct = default) => Task.Run(() => Apply(plan), ct);

    public ConfigurationOutcome Apply(ConfigurationPlan plan)
    {
        if (plan.HasErrors)
            return new ConfigurationOutcome(false, plan.Checks, null);
        string? backupId = null;
        if (plan.FileChanges.Count > 0)
        {
            var backup = _host.Backups.Create($"ConfigureEverything {plan.Profile.Name}", plan.FileChanges.Select(f => f.FilePath));
            backupId = backup.Id;
            try
            {
                foreach (var change in plan.FileChanges)
                {
                    change.Apply();
                    _log.Info($"Applied: {change.Description} ({change.FilePath})");
                }
            }
            catch (Exception ex)
            {
                _log.Error("Applying configuration failed; restoring backup", ex);
                _host.Backups.Restore(backup);
                var failed = plan.Checks.Append(CheckResult.Fail("Aplicar", $"{ex.Message}. Se ha restaurado la copia de seguridad.")).ToList();
                return new ConfigurationOutcome(false, failed, backupId);
            }
        }
        var verify = Verify(plan);
        var all = plan.Checks.Where(c => c.Status != CheckStatus.Error).Concat(verify).ToList();
        var ready = all.All(c => c.Status != CheckStatus.Error);
        _log.Info($"Configure Everything finished: ready={ready}");
        return new ConfigurationOutcome(ready, all, backupId);
    }

    /// <summary>Post-apply verification: read back every file and self-test the detector.</summary>
    public IReadOnlyList<CheckResult> Verify(ConfigurationPlan plan)
    {
        var results = new List<CheckResult>();
        var p = plan.Profile;
        if (plan.Project64 is { SupportsInputConfiguration: true } pj && p.Project64.ManageInputPlugin)
        {
            var ini = IniDocument.Load(pj.ConfigPath);
            var read = Pj64InputConfig.Read(ini, p.ControllerPort);
            var mismatches = N64ControlInfo.All.Where(c => read.Get(c) != p.Controller.Get(c)).ToList();
            results.Add(mismatches.Count == 0
                ? CheckResult.Ok("Verificación", "Controles escritos y releídos correctamente en Project64.cfg")
                : CheckResult.Fail("Verificación", "Controles distintos tras releer: " + string.Join(", ", mismatches)));
        }
        if (File.Exists(plan.SplitsPath))
        {
            try { SplitsFile.Read(plan.SplitsPath); results.Add(CheckResult.Ok("Verificación", "Splits válidos")); }
            catch (Exception ex) { results.Add(CheckResult.Fail("Verificación", "Splits: " + ex.Message)); }
        }
        if (plan.Module is not null)
        {
            var scenarios = Directory.Exists(Path.Combine(_host.Paths.BundledData, "simulations"))
                ? Directory.EnumerateFiles(Path.Combine(_host.Paths.BundledData, "simulations"), "*.json")
                    .Select(f => { try { return SimulationScenario.Load(f); } catch { return null; } })
                    .Where(s => s is not null && s.GameId == p.GameId && s.CategoryId == p.CategoryId && s.VersionId == p.VersionId)
                    .ToList()
                : new List<SimulationScenario?>();
            foreach (var s in scenarios)
            {
                var r = SimulationRunner.RunAsync(s!, plan.Module.CreateDetector(p.CategoryId, p.VersionId), LogHub.Null).GetAwaiter().GetResult();
                results.Add(r.Passed
                    ? CheckResult.Ok("AutoStop", $"Simulación '{s!.Name}' superada")
                    : CheckResult.Fail("AutoStop", $"Simulación '{s!.Name}' fallida ({r.FinishCommands} órdenes)"));
            }
        }
        return results;
    }

    private static string Sanitize(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }
}
