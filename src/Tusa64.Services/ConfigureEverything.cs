using Tusa64.AutoStop.Simulation;
using Tusa64.Core;
using Tusa64.Core.Config;
using Tusa64.Core.Logging;
using Tusa64.Core.Platform;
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

/// <summary>
/// One file (or registry key) that TUSA64 will modify, with a human-readable preview of each change.
/// For registry changes <see cref="RegistryValues"/> lists the HKCU values to back up and <see cref="FilePath"/> is the key path shown to the user.
/// </summary>
public sealed record PlannedFileChange(string FilePath, string Description, IReadOnlyList<string> Preview, Action Apply)
{
    public IReadOnlyList<(string SubKey, string Name)> RegistryValues { get; init; } = Array.Empty<(string, string)>();
    public bool IsRegistry => RegistryValues.Count > 0;
}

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
    /// <summary>Project64 1.6 managed following wermi's guide; <see cref="Pj64RomKey"/> is the Project64.rdb section of the chosen ROM.</summary>
    public bool Project64v16Managed { get; set; }
    public string? Pj64RomKey { get; set; }
    /// <summary>GLideN64.ini of LINK's GLideN64 when TUSA64 manages it (verified after applying).</summary>
    public string? GlideN64IniPath { get; set; }
    /// <summary>Metadata and autosplitter settings the splits file must have (checked again after applying).</summary>
    public RunSetup? RunSetup { get; set; }
    /// <summary>LiveSplit's settings.cfg when the game's autosplitter has to be active in it.</summary>
    public string? AutoSplitterSettingsPath { get; set; }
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
                var other = plan.Game?.Regions.FirstOrDefault(r => r.RomCrc1 == header.Crc1 && r.RomCrc2 == header.Crc2);
                if (region?.RomCrc1 is { } c1 && region.RomCrc2 is { } c2 && (header.Crc1 != c1 || header.Crc2 != c2))
                    checks.Add(CheckResult.Fail("ROM", other is not null
                        ? $"La ROM es {plan.Game!.Name} {other.Name}, pero el perfil es para {region.Name}. Elige la versión {other.Name} (el asistente la detecta sola al elegir la ROM)."
                        : $"La ROM ({header.InternalName}, {header.RdbKey}) no corresponde a {plan.Game!.Name} {region.Name}. ROMs modificadas o de otra región invalidan la run."));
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

        if (Project64v16.Applies(pj))
        {
            PlanProject64v16(plan, pj);
            return;
        }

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

    /// <summary>
    /// Project64 1.6 following wermi's official guide 100%: global settings in HKCU, ROM settings in Project64.rdb and the
    /// guide's plugins (only those already present in the Plugin folder; TUSA64 never downloads plugins on its own).
    /// </summary>
    private void PlanProject64v16(ConfigurationPlan plan, Project64Install pj)
    {
        var checks = plan.Checks;
        var profile = plan.Profile;
        var reg = _host.Registry;
        plan.Project64v16Managed = true;
        var guide = $"guía oficial ({Project64v16.GuideUrl})";

        // 1. Global settings (Options + Advanced tabs, Limit FPS).
        var global = Project64v16.GlobalDifferences(reg);
        var regPreview = global.Select(g => $"{g.Setting.Name}: {(g.Current is null ? $"(sin valor; por defecto {g.Setting.Pj64Default})" : g.Current.ToString())} → {g.Setting.Value}   [{g.Setting.Label}]").ToList();
        var regWrites = global.Select(g => (g.Setting.SubKey, g.Setting.Name, g.Setting.Value)).ToList();
        checks.Add(global.Count == 0
            ? CheckResult.Ok("Project64 1.6", $"Ajustes de Options/Advanced ya como en la {guide}; Limit FPS activado")
            : CheckResult.Ok("Project64 1.6", $"{global.Count} ajuste(s) de Options/Advanced se pondrán como en la {guide}"));

        // 2. Plugins recommended by the guide.
        var family = profile.Controller.Family;
        var linkGlideN64 = false; // graphics plugin after the plan is LINK's GLideN64
        foreach (var slot in new[] { Pj64v16PluginSlot.Graphics, Pj64v16PluginSlot.Audio, Pj64v16PluginSlot.Controller })
        {
            if (slot == Pj64v16PluginSlot.Controller && !profile.Project64.ManageInputPlugin) continue;
            var label = slot switch { Pj64v16PluginSlot.Graphics => "Gráficos", Pj64v16PluginSlot.Audio => "Audio", _ => "Mando" };
            var recommended = Project64v16.Recommended(slot, family);
            var current = Project64v16.CurrentDll(reg, slot);
            var currentPath = Path.Combine(pj.Directory, "Plugin", current);
            var currentMatch = File.Exists(currentPath) ? recommended.FirstOrDefault(p => Project64v16.Matches(p, currentPath)) : null;
            if (currentMatch is not null)
            {
                if (slot == Pj64v16PluginSlot.Graphics) linkGlideN64 = currentMatch == Project64v16.LinkGlideN64;
                checks.Add(CheckResult.Ok("Plugins", $"{label}: {currentMatch.Name} ({current}) — el de la guía"));
                continue;
            }
            if (Project64v16.FindRecommended(pj, slot, family) is { } found)
            {
                var name = Project64v16.DllValueName(slot);
                regPreview.Add($@"Dll\{name}: {current} → {found.FileName}   [{label}: {found.Plugin.Name}]");
                regWrites.Add((Project64v16.DllSubKey, name, RegValue.Str(found.FileName)));
                if (slot == Pj64v16PluginSlot.Graphics) linkGlideN64 = found.Plugin == Project64v16.LinkGlideN64;
                checks.Add(CheckResult.Ok("Plugins", $"{label}: se seleccionará {found.Plugin.Name} ({found.FileName}) como pide la guía"));
            }
            else
                checks.Add(CheckResult.Warn("Plugins", $"{label}: la guía recomienda {string.Join(" o ", recommended.Select(p => p.Name))} ({recommended[0].GuidePage}) y no está en la carpeta Plugin. Ahora se usa {current}. La build de wermi (v7) ya los trae."));
        }
        if (profile.Project64.ManageInputPlugin)
            checks.Add(CheckResult.Warn("Controles", "Asigna los botones en Options ▸ Configure Controller Plugin. La guía: zona muerta mínima y rango hasta ~80 en el ONVAL de Usamune; 'Real N64 Range' siempre desmarcado."));
        checks.Add(Project64v16.FixupsLikelyInstalled(pj)
            ? CheckResult.Ok("Plugins", "RSP: PJ64 Fixups parece instalado (RSP.dll + RSP.dat). Si funciona, el título de la ventana es \"LINK's Project 64\".")
            : CheckResult.Warn("Plugins", "RSP: la guía recomienda PJ64 Fixups (https://github.com/aglab2/PJ64Fixups/releases): sustituye Plugin\\RSP.dll y RSP.dat. TUSA64 no lo instala por su cuenta."));

        if (regWrites.Count > 0)
        {
            plan.FileChanges.Add(new PlannedFileChange(@"HKEY_CURRENT_USER\" + Project64v16.SubKey, "Ajustes de Project64 1.6 (registro de Windows)", regPreview,
                () => { foreach (var (k, n, v) in regWrites) reg.Set(k, n, v); })
            {
                RegistryValues = regWrites.Select(w => (w.Item1, w.Item2)).ToList(),
            });
        }

        // 2b. LINK's GLideN64 internal settings (Plugin\GLideN64.ini) as in the guide's screenshot.
        if (linkGlideN64) PlanGlideN64(plan, pj);
        checks.Add(CheckResult.Ok("Plugins", "Audio y mando: según la guía, Azimer (versión parcheada) y Octomino funcionan con sus valores por defecto; TUSA64 no toca su configuración interna."));

        // 3. ROM settings in Project64.rdb (per ROM: needs the ROM to know its RDB section).
        var rdbPath = Project64v16.RdbPath(pj);
        if (string.IsNullOrEmpty(profile.Project64.RomPath) || !File.Exists(profile.Project64.RomPath))
            checks.Add(CheckResult.Warn("Project64 1.6", "Elige la ROM en el perfil para poner sus ajustes (8 MB, Counter Factor 1…) como en la guía."));
        else if (!File.Exists(rdbPath))
            checks.Add(CheckResult.Fail("Project64 1.6", $"No existe {rdbPath}: la instalación de Project64 1.6 está incompleta."));
        else
        {
            try
            {
                var header = RomHeader.Read(profile.Project64.RomPath);
                var key = Project64v16.RdbSection(header);
                plan.Pj64RomKey = key;
                var rdb = RdbDocument.Load(rdbPath);
                var diffs = Project64v16.RomDifferences(rdb, key);
                if (diffs.Count == 0)
                    checks.Add(CheckResult.Ok("Project64 1.6", $"Ajustes de la ROM [{key}] ya como en la guía (8 MB, Counter Factor 1)"));
                else
                {
                    var preview = diffs.Select(d => $"[{key}] {d.Setting.Key}: {d.Current ?? "(sin valor)"} → {d.Setting.Value}   [{d.Setting.Label}]").ToList();
                    if (!rdb.HasSection(key)) preview.Insert(0, $"Se añadirá la sección [{key}] ({header.InternalName}) al final del archivo");
                    plan.FileChanges.Add(new PlannedFileChange(rdbPath, "Ajustes de la ROM (Project64.rdb)", preview, () =>
                    {
                        var doc = RdbDocument.Load(rdbPath);
                        foreach (var d in diffs) doc.Set(key, d.Setting.Key, d.Setting.Value);
                        doc.Save(rdbPath);
                    }));
                    checks.Add(CheckResult.Ok("Project64 1.6", $"{diffs.Count} ajuste(s) de la ROM [{key}] se pondrán como en la guía"));
                }
            }
            catch (Exception ex) { checks.Add(CheckResult.Fail("Project64 1.6", ex.Message)); }
        }

        if (plan.FileChanges.Count > 0 && _probe.IsProject64Running())
            checks.Add(CheckResult.Fail("Project64", "Cierra Project64 antes de aplicar cambios (guarda sus ajustes al cerrarse y tiene la RDB cargada)."));
    }

    private static void PlanGlideN64(ConfigurationPlan plan, Project64Install pj)
    {
        var checks = plan.Checks;
        var path = GlideN64Config.IniPath(pj);
        if (!File.Exists(path))
        {
            checks.Add(CheckResult.Warn("GLideN64", $"No existe {path}. Abre una vez Options ▸ Configure Graphics Plugin y pulsa OK; luego vuelve a aplicar. Guía: {GlideN64Config.GuidePage}"));
            return;
        }
        try
        {
            var ini = RdbDocument.Load(path);
            if (!GlideN64Config.CanEdit(ini))
            {
                checks.Add(CheckResult.Warn("GLideN64", $"Formato de {GlideN64Config.FileName} no reconocido (falta el perfil activo); TUSA64 no lo toca. Desactiva 'Emulate frame buffer' a mano. Guía: {GlideN64Config.GuidePage}"));
                return;
            }
            plan.GlideN64IniPath = path;
            var diffs = GlideN64Config.Differences(ini);
            if (diffs.Count == 0)
            {
                checks.Add(CheckResult.Ok("GLideN64", "Frame buffer desactivado, 720p y pestaña Emulation ya como en la guía"));
                return;
            }
            var preview = diffs.Select(d => $"{d.Setting.Group}\\{d.Setting.Key}: {d.Current ?? "(sin valor)"} → {d.Setting.Value}   [{d.Setting.Label}]").ToList();
            if (GlideN64Config.LayoutOf(ini) == GlideN64Layout.Legacy)
                preview.Add("Archivo en formato antiguo: el plugin lo leerá y lo convertirá a su formato de perfiles la próxima vez que se abra.");
            plan.FileChanges.Add(new PlannedFileChange(path, "Ajustes de LINK's GLideN64 (GLideN64.ini)", preview, () =>
            {
                var doc = RdbDocument.Load(path);
                GlideN64Config.Apply(doc, diffs.Select(d => d.Setting));
                doc.Save(path);
            }));
            var fb = diffs.Any(d => d.Setting.Required);
            checks.Add(CheckResult.Ok("GLideN64", $"{diffs.Count} ajuste(s) de GLideN64 se pondrán como en la guía" + (fb ? " (incluye desactivar el frame buffer, que añade retraso)" : "")));
        }
        catch (Exception ex) { checks.Add(CheckResult.Fail("GLideN64", ex.Message)); }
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
        var liveSplitOpen = ls is not null && _probe.IsLiveSplitRunning();

        var region = game.Regions.FirstOrDefault(r => r.VersionId == profile.VersionId);
        RunSetup? setup = category is null ? null : RunSetupBuilder.Build(game, region, category, profile.LiveSplit.RunOptions, profile.LiveSplit.UseAutoSplitter);
        plan.RunSetup = setup;

        var splits = profile.LiveSplit.SplitsPath;
        if (string.IsNullOrEmpty(splits))
            splits = Path.Combine(_host.Paths.Splits, category is null
                ? Sanitize($"{game.Name} - {profile.CategoryId}") + ".lss"
                : RunSetupBuilder.SplitsFileName(game, category, profile.LiveSplit.RunOptions));
        plan.SplitsPath = splits;
        if (File.Exists(splits))
        {
            try
            {
                var s = SplitsFile.Read(splits);
                checks.Add(CheckResult.Ok("Splits", $"{s.GameName} / {s.CategoryName}: {s.Segments.Count} segmento(s)"));
                if (setup is not null)
                {
                    var diffs = SplitsFile.RunSetupDifferences(splits, setup);
                    if (diffs.Count > 0)
                    {
                        plan.FileChanges.Add(new PlannedFileChange(splits, "Splits de LiveSplit: región, categoría y autosplitter (los tiempos se conservan)",
                            diffs.Select(d => $"{d.Field}: {(d.Current.Length == 0 ? "(vacío)" : d.Current)} → {d.Wanted}").ToList(),
                            () => SplitsFile.ApplyRunSetup(splits, setup)));
                        checks.Add(CheckResult.Ok("Splits", $"{diffs.Count} dato(s) del archivo de splits se ajustarán a {setup.Region} / {setup.CategoryName}; segmentos y tiempos no se tocan"));
                        if (liveSplitOpen)
                            checks.Add(CheckResult.Warn("Splits", "LiveSplit está abierto: si tiene estos splits cargados, ciérralo antes de aplicar o no guardes al cerrarlo (sobrescribiría los cambios)."));
                    }
                    if (setup.AutoSplitter is not null && category!.SplitTriggers.Count > 0 && s.Segments.Count != category.Splits.Count)
                        checks.Add(CheckResult.Warn("Autosplitter", $"Tus splits tienen {s.Segments.Count} segmento(s) y el autosplitter de {category.Name} está pensado para {category.Splits.Count}: {string.Join(", ", category.Splits)}. Los splits automáticos no caerán donde esperas."));
                }
            }
            catch (Exception ex) { checks.Add(CheckResult.Fail("Splits", $"Archivo de splits no válido: {ex.Message}")); }
        }
        else if (profile.LiveSplit.GenerateSplitsIfMissing)
        {
            var segments = profile.LiveSplit.Segments.Count > 0 ? profile.LiveSplit.Segments : category?.Splits ?? new List<string>();
            var layout = profile.LiveSplit.LayoutPath;
            var newSetup = setup ?? new RunSetup { GameName = game.Name, CategoryName = profile.CategoryId, Platform = game.LiveSplit.Platform, Region = region?.SrcRegion ?? "" };
            var preview = segments.Select(s => "Segmento: " + s).ToList();
            preview.Add($"Región: {newSetup.Region} · Plataforma: {newSetup.Platform} (emulador)");
            preview.AddRange(newSetup.Variables.Select(v => $"Variable {v.Key}: {v.Value}"));
            if (newSetup.AutoSplitter is { } a)
                preview.Add("Autosplitter: " + string.Join(", ", a.Settings.Where(kv => kv.Value).Select(kv => kv.Key)));
            plan.FileChanges.Add(new PlannedFileChange(splits, "Splits de LiveSplit (nuevo)", preview,
                () => SplitsFile.Save(SplitsFile.Create(newSetup, segments, layout), splits)));
            checks.Add(CheckResult.Ok("Splits", $"Se crearán {segments.Count} segmento(s) en {splits}"));
        }
        else checks.Add(CheckResult.Fail("Splits", $"No existe {splits}"));

        if (setup?.AutoSplitter is not null && category is not null && game.LiveSplit.AutoSplitter is { } asl)
        {
            checks.Add(CheckResult.Ok("Autosplitter", $"{asl.Description}: " + string.Join(" · ", RunSetupBuilder.DescribeSplits(category))
                + (string.IsNullOrEmpty(game.LiveSplit.Notes) ? "" : ". " + game.LiveSplit.Notes)));
            PlanAutoSplitterActivation(plan, ls, asl, liveSplitOpen);
        }
        else if (!profile.LiveSplit.UseAutoSplitter)
            checks.Add(CheckResult.Skip("Autosplitter", "Desactivado en el perfil: TUSA64 no toca los ajustes del autosplitter."));

        plan.LayoutPath = profile.LiveSplit.LayoutPath;
        if (!string.IsNullOrEmpty(plan.LayoutPath))
            checks.Add(LayoutLibrary.TryRead(plan.LayoutPath) is { } l
                ? CheckResult.Ok("Layout", $"{l.Name}: {l.Components.Count} componente(s)")
                : CheckResult.Fail("Layout", $"Layout no válido o inexistente: {plan.LayoutPath}"));
        else checks.Add(CheckResult.Skip("Layout", "Se usará el layout actual de LiveSplit"));
    }

    /// <summary>LiveSplit only loads a game's autosplitter when the game is in settings.cfg's active list ("Activate" in Edit Splits).</summary>
    private static void PlanAutoSplitterActivation(ConfigurationPlan plan, LiveSplitInstall? ls, AutoSplitterDefinition asl, bool liveSplitOpen)
    {
        var checks = plan.Checks;
        const string manual = "En LiveSplit: clic derecho ▸ Edit Splits… ▸ botón Activate (junto al nombre del juego).";
        if (ls is null) return;
        var cfg = LiveSplitInstallation.SettingsPath(ls);
        bool? active;
        try { active = LiveSplitInstallation.IsAutoSplitterActive(cfg, asl.Name); }
        catch (Exception ex) { checks.Add(CheckResult.Warn("Autosplitter", $"No se pudo leer {cfg}: {ex.Message}. {manual}")); return; }
        if (active == true)
        {
            plan.AutoSplitterSettingsPath = cfg;
            checks.Add(CheckResult.Ok("Autosplitter", $"El autosplitter de {asl.Name} ya está activado en LiveSplit"));
        }
        else if (active is null)
            checks.Add(CheckResult.Warn("Autosplitter", $"LiveSplit aún no tiene settings.cfg (ábrelo y ciérralo una vez y vuelve a preparar el plan), o actívalo a mano. {manual}"));
        else if (liveSplitOpen)
            checks.Add(CheckResult.Warn("Autosplitter", $"Cierra LiveSplit para que TUSA64 active el autosplitter (LiveSplit reescribe settings.cfg al cerrarse), o actívalo a mano. {manual}"));
        else
        {
            plan.AutoSplitterSettingsPath = cfg;
            plan.FileChanges.Add(new PlannedFileChange(cfg, $"LiveSplit: activar el autosplitter de {asl.Name} (settings.cfg)",
                new[] { $"ActiveAutoSplitters: + {asl.Name}", "LiveSplit descargará el script la primera vez que cargue los splits (necesita internet)." },
                () => LiveSplitInstallation.ActivateAutoSplitter(cfg, asl.Name)));
            checks.Add(CheckResult.Ok("Autosplitter", $"Se activará el autosplitter de {asl.Name} en LiveSplit"));
        }
    }

    public Task<ConfigurationOutcome> ApplyAsync(ConfigurationPlan plan, CancellationToken ct = default) => Task.Run(() => Apply(plan), ct);

    public ConfigurationOutcome Apply(ConfigurationPlan plan)
    {
        if (plan.HasErrors)
            return new ConfigurationOutcome(false, plan.Checks, null);
        string? backupId = null;
        if (plan.FileChanges.Count > 0)
        {
            var backup = _host.Backups.Create($"ConfigureEverything {plan.Profile.Name}",
                plan.FileChanges.Where(f => !f.IsRegistry).Select(f => f.FilePath),
                plan.FileChanges.SelectMany(f => f.RegistryValues));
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
        if (plan.Project64v16Managed && plan.Project64 is { } pj16)
        {
            var global = Project64v16.GlobalDifferences(_host.Registry);
            results.Add(global.Count == 0
                ? CheckResult.Ok("Verificación", "Ajustes globales de Project64 1.6 releídos: coinciden con la guía")
                : CheckResult.Fail("Verificación", "Ajustes de Project64 1.6 distintos tras releer: " + string.Join(", ", global.Select(g => g.Setting.Name))));
            var rdbPath = Project64v16.RdbPath(pj16);
            if (plan.Pj64RomKey is { } key && File.Exists(rdbPath))
            {
                var rom = Project64v16.RomDifferences(RdbDocument.Load(rdbPath), key);
                results.Add(rom.Count == 0
                    ? CheckResult.Ok("Verificación", $"Ajustes de la ROM [{key}] releídos en Project64.rdb: coinciden con la guía")
                    : CheckResult.Fail("Verificación", "Ajustes de la ROM distintos tras releer: " + string.Join(", ", rom.Select(r => r.Setting.Key))));
            }
        }
        if (plan.GlideN64IniPath is { } gPath && File.Exists(gPath))
        {
            var g = GlideN64Config.Differences(RdbDocument.Load(gPath));
            results.Add(g.Count == 0
                ? CheckResult.Ok("Verificación", "GLideN64.ini releído: frame buffer desactivado y ajustes como en la guía")
                : CheckResult.Fail("Verificación", "GLideN64.ini distinto tras releer: " + string.Join(", ", g.Select(d => d.Setting.Key))));
        }
        if (File.Exists(plan.SplitsPath))
        {
            try
            {
                SplitsFile.Read(plan.SplitsPath);
                var diffs = plan.RunSetup is { } setup ? SplitsFile.RunSetupDifferences(plan.SplitsPath, setup) : Array.Empty<SplitsFile.Difference>();
                results.Add(diffs.Count == 0
                    ? CheckResult.Ok("Verificación", plan.RunSetup is { } rs ? $"Splits válidos: {rs.CategoryName}, {rs.Region}" + (rs.AutoSplitter is null ? "" : ", autosplitter configurado") : "Splits válidos")
                    : CheckResult.Fail("Verificación", "Splits distintos tras releer: " + string.Join(", ", diffs.Select(d => d.Field))));
            }
            catch (Exception ex) { results.Add(CheckResult.Fail("Verificación", "Splits: " + ex.Message)); }
        }
        if (plan.AutoSplitterSettingsPath is { } cfg && plan.Game?.LiveSplit.AutoSplitter is { } asl)
        {
            try
            {
                results.Add(LiveSplitInstallation.IsAutoSplitterActive(cfg, asl.Name) == true
                    ? CheckResult.Ok("Verificación", $"Autosplitter de {asl.Name} activado en LiveSplit")
                    : CheckResult.Fail("Verificación", $"El autosplitter de {asl.Name} no aparece activado en {cfg}"));
            }
            catch (Exception ex) { results.Add(CheckResult.Fail("Verificación", "settings.cfg: " + ex.Message)); }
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
