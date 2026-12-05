using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tusa64.App.Infrastructure;
using Tusa64.Core.Config;
using Tusa64.Installer;
using Tusa64.Project64;

namespace Tusa64.App.ViewModels;

public sealed partial class PluginSlot : ObservableObject
{
    public PluginSlot(PluginKind kind, string label) { Kind = kind; Label = label; }
    public PluginKind Kind { get; }
    public string Label { get; }
    public ObservableCollection<string> Available { get; } = new();
    [ObservableProperty] private string? current;
    [ObservableProperty] private string? selected;
}

public sealed partial class Project64ViewModel : PageViewModel
{
    public Project64ViewModel(AppState state) : base(state)
    {
        Slots.Add(new PluginSlot(PluginKind.Graphics, "Vídeo"));
        Slots.Add(new PluginSlot(PluginKind.Audio, "Audio"));
        Slots.Add(new PluginSlot(PluginKind.Controller, "Entrada"));
        Slots.Add(new PluginSlot(PluginKind.Rsp, "RSP"));
        var src = state.Host.Sources.Find("project64");
        officialPage = src?.OfficialPage ?? "https://www.pj64-emu.com/";
        sourceNotes = src?.Notes ?? "";
    }

    public override string Title => "Project64";

    public ObservableCollection<Project64Install> Installs { get; } = new();
    public ObservableCollection<PluginSlot> Slots { get; } = new();

    [ObservableProperty] private Project64Install? selected;
    [ObservableProperty] private string details = "";
    [ObservableProperty] private string recommendation = "";
    [ObservableProperty] private bool canEditConfig;
    [ObservableProperty] private string officialPage;
    [ObservableProperty] private string sourceNotes;
    [ObservableProperty] private string zipPath = "";
    [ObservableProperty] private string zipHash = "";
    [ObservableProperty] private string expectedHash = "";
    [ObservableProperty] private string installTarget = "";
    [ObservableProperty] private bool busy;

    public override void OnShown() => Detect();

    [RelayCommand]
    private void Detect()
    {
        var keep = Selected?.Directory ?? State.Host.Settings.Project64Directory;
        Installs.Clear();
        State.RunSafe("Detectar Project64", () =>
        {
            var extra = new[] { State.Host.Settings.Project64Directory, State.ActiveProfile?.Project64.InstallDirectory ?? "" }
                .Where(s => !string.IsNullOrEmpty(s));
            foreach (var i in Project64Installation.Detect(extra)) Installs.Add(i);
        });
        Selected = Installs.FirstOrDefault(i => string.Equals(i.Directory, keep, StringComparison.OrdinalIgnoreCase)) ?? Installs.FirstOrDefault();
        if (Selected is null) Details = "No se encontró Project64. Elige su carpeta o instálalo con la sección de abajo.";
    }

    [RelayCommand]
    private void Browse()
    {
        var d = Dialogs.PickFolder("Carpeta de Project64");
        if (d is null) return;
        var i = Project64Installation.FromDirectory(d);
        if (i is null) { Dialogs.Error("Project64", "No hay Project64.exe en esa carpeta."); return; }
        if (!Installs.Any(x => x.Directory == i.Directory)) Installs.Add(i);
        Selected = i;
    }

    partial void OnSelectedChanged(Project64Install? value)
    {
        foreach (var s in Slots) { s.Available.Clear(); s.Current = null; s.Selected = null; }
        CanEditConfig = false;
        if (value is null) return;
        State.Host.SaveSettings(State.Host.Settings with { Project64Directory = value.Directory });
        Details = $"Versión {value.DisplayVersion} · {FlavorText(value.Flavor)}\n{value.ExePath}";
        var game = State.ActiveProfile is { } p ? State.Host.Games.Find(p.GameId) : null;
        Recommendation = game is null || game.Emulator.Project64Versions.Count == 0
            ? ""
            : $"{game.Name}: el reglamento recomienda Project64 {string.Join(", ", game.Emulator.Project64Versions)}. {game.Emulator.Notes}";

        if (Project64v16.Applies(value))
        {
            var pending = Project64v16.GlobalDifferences(State.Host.Registry).Count;
            Details += pending == 0
                ? "\nAjustes de Options/Advanced como en la guía oficial de wermi (Limit FPS activado)."
                : $"\n{pending} ajuste(s) de Options/Advanced distintos de la guía oficial de wermi. 'Configurarlo todo' los aplica (registro + Project64.rdb + plugins de la guía), con vista previa y copia de seguridad.";
            try
            {
                var gli = GlideN64Config.IniPath(value);
                if (File.Exists(gli) && RdbDocument.Load(gli) is var ini && GlideN64Config.Location(ini, GlideN64Config.Settings[0]) is { } at)
                {
                    var fb = ini.Get(at.Section, at.Key)?.Trim();
                    var g = GlideN64Config.Differences(ini).Count;
                    Details += fb == "1"
                        ? "\n⚠ GLideN64: 'Emulate frame buffer' está activado; la guía pide desactivarlo (añade retraso)."
                        : g == 0 ? "\nGLideN64: ajustes como en la guía (frame buffer desactivado, 720p)." : $"\nGLideN64: {g} ajuste(s) distintos de la guía (frame buffer desactivado).";
                }
            }
            catch (IOException) { }
            if (IsUnderProgramFiles(value)) Details += "\n⚠ Está dentro de Program Files: la guía pide instalarlo en otra carpeta (p. ej. C:\\Project64 1.6).";
            return;
        }
        if (!value.UsesConfigFile)
        {
            Details += "\nEsta versión guarda la configuración en el registro de Windows: TUSA64 no la modifica (puedes abrirla y lanzarla desde aquí).";
            return;
        }
        CanEditConfig = true;
        State.RunSafe("Leer configuración", () =>
        {
            var cfg = File.Exists(value.ConfigPath) ? Project64Config.Load(value.ConfigPath) : new Project64Config(IniDocument.Parse(""));
            foreach (var s in Slots)
            {
                foreach (var dll in Project64Config.ListPlugins(value, s.Kind)) s.Available.Add(dll);
                s.Current = cfg.GetPlugin(s.Kind);
                s.Selected = s.Available.FirstOrDefault(a => string.Equals(a, s.Current, StringComparison.OrdinalIgnoreCase)) ?? s.Current;
            }
        });
        if (!value.SupportsInputConfiguration)
            Details += "\nTUSA64 solo escribe controles en Project64 3.0.x (formato verificado en su código fuente).";
    }

    private static bool IsUnderProgramFiles(Project64Install i) => Project64Installation.IsUnderProgramFiles(i.Directory);

    private static string FlavorText(Project64Flavor f) => f switch
    {
        Project64Flavor.Legacy1x => "1.x clásico (registro de Windows)",
        Project64Flavor.V2 => "2.x",
        Project64Flavor.V3 => "3.x (controles gestionables por TUSA64)",
        Project64Flavor.V4Dev => "4.x / desarrollo",
        _ => f.ToString(),
    };

    [RelayCommand]
    private void SavePlugins()
    {
        var i = Selected;
        if (i is null || !CanEditConfig) return;
        if (Project64Installation.IsRunning()) { Dialogs.Error("Project64", "Cierra Project64 primero: sobrescribe su configuración al salir."); return; }
        var changes = Slots.Where(s => !string.IsNullOrEmpty(s.Selected) && !string.Equals(s.Selected, s.Current, StringComparison.OrdinalIgnoreCase)).ToList();
        if (changes.Count == 0) { State.Notify("No hay cambios de plugins."); return; }
        var text = string.Join("\n", changes.Select(c => $"• {c.Label}: {c.Current} → {c.Selected}"));
        if (!Dialogs.Confirm("Cambiar plugins", $"{text}\n\nSe hará una copia de seguridad de Project64.cfg. ¿Continuar?")) return;
        State.RunSafe("Cambiar plugins", () =>
        {
            State.Host.Backups.Create("Plugins Project64", new[] { i.ConfigPath });
            var cfg = File.Exists(i.ConfigPath) ? Project64Config.Load(i.ConfigPath) : new Project64Config(IniDocument.Parse(""));
            foreach (var c in changes) cfg.SetPlugin(c.Kind, c.Selected!, "usuario");
            Directory.CreateDirectory(Path.GetDirectoryName(i.ConfigPath)!);
            cfg.Save(i.ConfigPath);
            State.Notify("Plugins actualizados (copia de seguridad creada).", NotifyLevel.Success);
        });
        OnSelectedChanged(i);
    }

    [RelayCommand]
    private void OpenFolder() { if (Selected is not null) Dialogs.OpenInShell(Selected.Directory); }

    [RelayCommand]
    private void Launch()
    {
        if (Selected is null) return;
        State.RunSafe("Abrir Project64", () =>
        {
            var rom = State.ActiveProfile?.Project64.RomPath;
            Project64Installation.Launch(Selected, string.IsNullOrEmpty(rom) || !File.Exists(rom) ? null : rom);
        });
    }

    [RelayCommand]
    private void OpenOfficialPage() => Dialogs.OpenInShell(OfficialPage);

    [RelayCommand]
    private async Task PickZipAsync()
    {
        var f = Dialogs.OpenFile("Paquete de la guía (.exe) o zip oficial de Project64", "Paquete de Project64|*.exe;*.zip");
        if (f is null) return;
        ZipPath = f;
        Busy = true;
        await State.RunSafeAsync("Calcular SHA-256", async () => ZipHash = await Tusa64.Core.IO.FileHasher.Sha256Async(f));
        Busy = false;
    }

    [RelayCommand]
    private void PickInstallTarget()
    {
        var d = Dialogs.PickFolder("Carpeta de destino (vacía)");
        if (d is not null) InstallTarget = d;
    }

    [RelayCommand]
    private async Task InstallFromZipAsync()
    {
        if (string.IsNullOrEmpty(ZipPath) || string.IsNullOrEmpty(InstallTarget)) { State.Notify("Elige el paquete y una carpeta de destino vacía.", NotifyLevel.Warning); return; }
        if (Project64Installation.IsUnderProgramFiles(InstallTarget) &&
            !Dialogs.Confirm("Program Files", "La guía oficial pide instalar Project64 1.6 fuera de Program Files (p. ej. C:\\Project64 1.6): Windows redirige sus escrituras a VirtualStore. ¿Instalar ahí igualmente?"))
            return;
        Busy = true;
        await State.RunSafeAsync("Instalar Project64", async () =>
        {
            var src = State.Host.Sources.Find("project64");
            var isExe = ZipPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
            var sha = await Tusa64.Core.IO.FileHasher.Sha256Async(ZipPath);
            // The guide's package is matched by content (browsers rename downloads). Never delete a file the user picked.
            var byContent = src?.KnownSha256.Values.FirstOrDefault(v => Tusa64.Core.IO.FileHasher.HashEquals(v, sha));
            var verification = byContent is not null
                ? new DownloadResult(ZipPath, sha, true, "TUSA64 sources manifest")
                : !string.IsNullOrWhiteSpace(ExpectedHash) && Tusa64.Core.IO.FileHasher.HashEquals(sha, ExpectedHash.Trim())
                    ? new DownloadResult(ZipPath, sha, true, "hash introducido por el usuario")
                    : new DownloadResult(ZipPath, sha, false, "sin hash publicado — compara el SHA-256 tú mismo");
            if (isExe)
            {
                // Never run an executable TUSA64 cannot match against a known hash.
                if (!verification.Verified)
                    throw new InvalidOperationException($"Este .exe no coincide con el paquete de la guía (SHA-256 {verification.Sha256}). TUSA64 solo ejecuta el paquete verificado; descárgalo desde {OfficialPage}.");
                if (Directory.Exists(InstallTarget) && Directory.EnumerateFileSystemEntries(InstallTarget).Any())
                    throw new IOException($"La carpeta {InstallTarget} no está vacía; elige una vacía (TUSA64 nunca sobrescribe una instalación).");
                if (!Dialogs.Confirm("Paquete de la guía verificado", $"SHA-256 correcto ({verification.Sha256[..16]}…).\n\nSe ejecutará el autoextraíble de 7-Zip para extraerlo en:\n{InstallTarget}\n\n¿Continuar?"))
                    return;
                Directory.CreateDirectory(InstallTarget);
                using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(ZipPath, $"-o\"{InstallTarget}\" -y") { UseShellExecute = true })
                              ?? throw new InvalidOperationException("No se pudo ejecutar el paquete.");
                await p.WaitForExitAsync();
            }
            else
            {
                if (!verification.Verified &&
                    !Dialogs.Confirm("Sin verificación", $"No hay un hash publicado con el que comparar este archivo.\nSHA-256: {verification.Sha256}\n\nCompáralo tú con el publicado en la web oficial. ¿Instalar igualmente?"))
                    return;
                await Task.Run(() => State.Host.Installer.ExtractZip(ZipPath, InstallTarget));
            }
            var i = FindInstall(InstallTarget, 3)
                    ?? throw new InvalidOperationException(isExe
                        ? "No se encontró Project64.exe tras la extracción. Si el autoextraíble te pidió otra carpeta, elígela con 'Buscar carpeta…'."
                        : "El zip no contenía Project64.exe");
            Installs.Add(i);
            Selected = i;
            State.Notify($"Project64 {i.DisplayVersion} instalado en {i.Directory} ({verification.VerificationSource}).", NotifyLevel.Success);
        });
        Busy = false;
    }

    private static Project64Install? FindInstall(string dir, int depth)
    {
        if (!Directory.Exists(dir)) return null;
        if (Project64Installation.FromDirectory(dir) is { } i) return i;
        return depth <= 0 ? null : Directory.EnumerateDirectories(dir).Select(d => FindInstall(d, depth - 1)).FirstOrDefault(x => x is not null);
    }

}
