using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tusa64.App.Infrastructure;
using Tusa64.Installer;
using Tusa64.LiveSplit;

namespace Tusa64.App.ViewModels;

public sealed partial class LiveSplitViewModel : PageViewModel
{
    public LiveSplitViewModel(AppState state) : base(state)
    {
        void Saved(string path)
        {
            ReloadLayouts();
            SelectedLayout = Layouts.FirstOrDefault(l => string.Equals(l.Path, path, StringComparison.OrdinalIgnoreCase)) ?? SelectedLayout;
        }
        Designer = new LayoutDesignerViewModel(state, Saved);
        Pixel = new PixelLayoutViewModel(state, Saved);
    }

    public LayoutDesignerViewModel Designer { get; }
    public PixelLayoutViewModel Pixel { get; }

    public override string Title => "LiveSplit";

    public ObservableCollection<LayoutInfo> Layouts { get; } = new();
    public ObservableCollection<string> Segments { get; } = new();

    [ObservableProperty] private string installInfo = "";
    [ObservableProperty] private LiveSplitInstall? install;
    [ObservableProperty] private string connection = "Sin conectar";
    [ObservableProperty] private string phase = "—";
    [ObservableProperty] private string splitInfo = "";
    [ObservableProperty] private bool connected;
    [ObservableProperty] private LayoutInfo? selectedLayout;
    [ObservableProperty] private string splitsPath = "";
    [ObservableProperty] private string splitsInfo = "";
    [ObservableProperty] private bool busy;
    [ObservableProperty] private string downloadStatus = "";

    public override void OnShown()
    {
        Detect();
        ReloadLayouts();
        LoadSplits();
        _ = RefreshAsync();
    }

    [RelayCommand]
    private void Detect()
    {
        State.RunSafe("Detectar LiveSplit", () =>
        {
            Install = LiveSplitInstallation.FromDirectory(State.Host.Settings.LiveSplitDirectory) ?? LiveSplitInstallation.Detect();
            InstallInfo = Install is null
                ? "LiveSplit no encontrado. Elige su carpeta o descárgalo (GitHub oficial, hash verificado)."
                : Install.Version is null ? $"LiveSplit en {Install.Directory}" : $"LiveSplit {Install.Version} en {Install.Directory}";
            if (Install is not null && Install.Directory != State.Host.Settings.LiveSplitDirectory)
                State.Host.SaveSettings(State.Host.Settings with { LiveSplitDirectory = Install.Directory });
        });
    }

    [RelayCommand]
    private void Browse()
    {
        var d = Dialogs.PickFolder("Carpeta de LiveSplit");
        if (d is null) return;
        var i = LiveSplitInstallation.FromDirectory(d);
        if (i is null) { Dialogs.Error("LiveSplit", "No hay LiveSplit.exe en esa carpeta."); return; }
        State.Host.SaveSettings(State.Host.Settings with { LiveSplitDirectory = i.Directory });
        Detect();
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        var st = await State.Host.LiveSplit.GetStatusAsync();
        Connected = st.Connected;
        Connection = st.Connected ? $"Conectado por {st.Transport}" + (st.Version is null ? "" : $" · LiveSplit {st.Version}") : "Sin conexión con el servidor de LiveSplit";
        Phase = st.Connected ? MainViewModel.PhaseText(st.Phase) : "—";
        SplitInfo = st.SplitCount is int n ? $"Segmento {(st.SplitIndex ?? -1) + 1} de {n}" : "";
    }

    private async Task Send(string command)
    {
        await State.RunSafeAsync($"LiveSplit '{command}'", async () =>
        {
            if (!await State.Host.LiveSplit.SendAsync(command)) State.Notify($"'{command}' ignorado (duplicado reciente).", NotifyLevel.Warning);
            await Task.Delay(80);
            await RefreshAsync();
        });
    }

    [RelayCommand] private Task StartTimer() => State.RunSafeAsync("Iniciar", async () => { await State.Host.LiveSplit.StartIfStoppedAsync(); await RefreshAsync(); });
    [RelayCommand] private Task Split() => Send("split");
    [RelayCommand] private Task Unsplit() => Send("unsplit");
    [RelayCommand] private Task SkipSplit() => Send("skipsplit");
    [RelayCommand] private Task Pause() => Send("pause");
    [RelayCommand] private Task Resume() => Send("resume");
    [RelayCommand]
    private Task Reset() => Dialogs.Confirm("Reiniciar timer", "¿Reiniciar el intento actual en LiveSplit?") ? Send("reset") : Task.CompletedTask;
    [RelayCommand]
    private Task Finish() => State.RunSafeAsync("Terminar run", async () =>
    {
        var ok = await State.Host.LiveSplit.FinishRunAsync();
        State.Notify(ok ? "Run terminada en LiveSplit." : "LiveSplit no estaba en marcha o no confirmó el final.", ok ? NotifyLevel.Success : NotifyLevel.Warning);
        await RefreshAsync();
    });

    [RelayCommand]
    private void Launch()
    {
        if (Install is null) return;
        var p = State.ActiveProfile;
        State.RunSafe("Abrir LiveSplit", () => LiveSplitInstallation.Launch(Install,
            p is not null && File.Exists(p.LiveSplit.SplitsPath) ? p.LiveSplit.SplitsPath : null,
            p is not null && File.Exists(p.LiveSplit.LayoutPath) ? p.LiveSplit.LayoutPath : null));
    }

    [RelayCommand]
    private void EnableTcpServer()
    {
        if (Install is null) return;
        if (LiveSplitInstallation.IsRunning()) { Dialogs.Error("LiveSplit", "Cierra LiveSplit primero: reescribe settings.cfg al salir."); return; }
        if (!Dialogs.Confirm("Servidor TCP", "TUSA64 usa la tubería con nombre de LiveSplit, que siempre está activa. Activar también el servidor TCP (puerto 16834) al iniciar LiveSplit es opcional.\n\nSe hará copia de seguridad de settings.cfg. ¿Continuar?")) return;
        State.RunSafe("Activar servidor TCP", () =>
        {
            State.Host.Backups.Create("LiveSplit settings", new[] { LiveSplitInstallation.SettingsPath(Install) });
            LiveSplitInstallation.EnableTcpServerOnStartup(Install);
            State.Notify("Servidor TCP activado al iniciar LiveSplit.", NotifyLevel.Success);
        });
    }

    [RelayCommand]
    private async Task DownloadAsync()
    {
        var src = State.Host.Sources.Find("livesplit");
        if (src is null) return;
        var target = Dialogs.PickFolder("Carpeta vacía donde instalar LiveSplit");
        if (target is null) return;
        Busy = true;
        await State.RunSafeAsync("Descargar LiveSplit", async () =>
        {
            DownloadStatus = $"Buscando la última versión en github.com/{src.Repository}…";
            var release = await new GitHubReleaseResolver(State.Host.Http).GetLatestAsync(src.Repository);
            var asset = GitHubReleaseResolver.PickAsset(release, src.AssetPattern) ?? throw new InvalidOperationException($"La release {release.Tag} no tiene un archivo que coincida con {src.AssetPattern}");
            DownloadStatus = $"Descargando {asset.Name} ({asset.Size / 1024 / 1024.0:0.0} MB)…";
            var progress = new Progress<double>(p => DownloadStatus = $"Descargando {asset.Name}: {p:P0}");
            src.KnownSha256.TryGetValue(asset.Name, out var known);
            var result = await State.Host.Installer.DownloadAsync(asset.DownloadUrl, asset.Name, asset.Sha256, known, progress);
            if (!result.Verified &&
                !Dialogs.Confirm("Sin verificación", $"GitHub no publicó un hash para este archivo.\nSHA-256: {result.Sha256}\n¿Instalar igualmente?"))
                return;
            await Task.Run(() => State.Host.Installer.ExtractZip(result.FilePath, target));
            var i = LiveSplitInstallation.FromDirectory(target) ?? throw new InvalidOperationException("El zip no contenía LiveSplit.exe");
            State.Host.SaveSettings(State.Host.Settings with { LiveSplitDirectory = i.Directory });
            DownloadStatus = $"Instalado LiveSplit {release.Tag} ({result.VerificationSource}).";
            Detect();
        });
        Busy = false;
    }

    private void ReloadLayouts()
    {
        Layouts.Clear();
        State.RunSafe("Layouts", () => { foreach (var l in State.Host.Layouts.List()) Layouts.Add(l); });
        var active = State.ActiveProfile?.LiveSplit.LayoutPath;
        SelectedLayout = Layouts.FirstOrDefault(l => string.Equals(l.Path, active, StringComparison.OrdinalIgnoreCase));
    }

    [RelayCommand]
    private void ImportLayout()
    {
        var f = Dialogs.OpenFile("Importar layout de LiveSplit", "Layout|*.lsl");
        if (f is null) return;
        State.RunSafe("Importar layout", () =>
        {
            var l = State.Host.Layouts.Import(f);
            ReloadLayouts();
            SelectedLayout = Layouts.FirstOrDefault(x => x.Path == l.Path);
            State.Notify($"Layout '{l.Name}' importado (copia; el original no se modifica).", NotifyLevel.Success);
        });
    }

    [RelayCommand]
    private void CloneLayout()
    {
        if (SelectedLayout is null) return;
        State.RunSafe("Duplicar layout", () =>
        {
            var l = State.Host.Layouts.Clone(SelectedLayout.Path, SelectedLayout.Name + " (copia)");
            ReloadLayouts();
            SelectedLayout = Layouts.FirstOrDefault(x => x.Path == l.Path);
        });
    }

    [RelayCommand]
    private void DeleteLayout()
    {
        if (SelectedLayout is null || !Dialogs.Confirm("Eliminar layout", $"¿Eliminar '{SelectedLayout.Name}' de la biblioteca de TUSA64?")) return;
        State.RunSafe("Eliminar layout", () => { State.Host.Layouts.Delete(SelectedLayout.Path); ReloadLayouts(); });
    }

    [RelayCommand]
    private void UseLayoutInProfile()
    {
        var p = State.ActiveProfile;
        if (p is null || SelectedLayout is null) return;
        State.RunSafe("Asignar layout", () =>
        {
            State.SaveProfile(p with { LiveSplit = p.LiveSplit with { LayoutPath = SelectedLayout.Path } });
            if (File.Exists(p.LiveSplit.SplitsPath)) SplitsFile.SetLayoutPath(p.LiveSplit.SplitsPath, SelectedLayout.Path);
            State.Notify($"Layout '{SelectedLayout.Name}' asignado al perfil.", NotifyLevel.Success);
        });
    }

    [RelayCommand]
    private void SwitchLayoutNow()
    {
        if (SelectedLayout is null) return;
        _ = SendSwitch("switchlayout " + SelectedLayout.Path);
    }

    /// <summary>
    /// switchlayout/switchsplits only exist in LiveSplit builds newer than 1.8.37, and LiveSplit ignores unknown
    /// commands without answering. Those builds also answer "getlivesplitversion"; if it went unanswered, warn.
    /// </summary>
    private async Task SendSwitch(string command)
    {
        await Send(command);
        if (Connected && !State.Host.LiveSplit.IsSupported("getlivesplitversion"))
            State.Notify("Tu LiveSplit no admite cambiar layout/splits por comando (requiere una versión posterior a 1.8.37). Ábrelos desde LiveSplit o con 'Abrir con el perfil'.", NotifyLevel.Warning);
    }

    private void LoadSplits()
    {
        Segments.Clear();
        var p = State.ActiveProfile;
        SplitsPath = p?.LiveSplit.SplitsPath ?? "";
        if (p is null) { SplitsInfo = "Sin perfil activo."; return; }
        if (!File.Exists(SplitsPath)) { SplitsInfo = "Los splits se generarán con 'Configurar todo'."; foreach (var s in p.LiveSplit.Segments) Segments.Add(s); return; }
        State.RunSafe("Leer splits", () =>
        {
            var s = SplitsFile.Read(SplitsPath);
            SplitsInfo = $"{s.GameName} — {s.CategoryName} · {s.AttemptCount} intento(s)";
            foreach (var seg in s.Segments) Segments.Add(seg);
        });
    }

    [RelayCommand]
    private void ImportSplits()
    {
        var p = State.ActiveProfile;
        if (p is null) return;
        var f = Dialogs.OpenFile("Usar splits existentes", "Splits|*.lss");
        if (f is null) return;
        State.RunSafe("Usar splits", () =>
        {
            SplitsFile.Read(f); // validate
            State.SaveProfile(p with { LiveSplit = p.LiveSplit with { SplitsPath = f, GenerateSplitsIfMissing = false } });
            LoadSplits();
            State.Notify("El perfil usará tus splits. TUSA64 solo los cambia si aplicas 'Configurar todo', que antes enseña cada cambio y hace copia de seguridad.", NotifyLevel.Success);
        });
    }

    [RelayCommand]
    private void OpenSplitsInLiveSplit()
    {
        if (File.Exists(SplitsPath)) _ = SendSwitch("switchsplits " + SplitsPath);
    }
}
