using System.Diagnostics;
using System.Reflection;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tusa64.App.Infrastructure;
using Tusa64.Installer;

namespace Tusa64.App.ViewModels;

/// <summary>"Buscar actualizaciones": checks GitHub Releases, shows what is new and installs it (verified) in one click.</summary>
public sealed partial class UpdateViewModel : ObservableObject
{
    private readonly AppState _state;
    private UpdateCheck? _check;

    public UpdateViewModel(AppState state)
    {
        _state = state;
        var info = typeof(UpdateViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        Current = AppVersion.TryParse(info) ?? AppVersion.TryParse(typeof(UpdateViewModel).Assembly.GetName().Version?.ToString()) ?? new AppVersion(new Version(0, 0, 0), "");
#if TUSA_LEGACY
        const bool legacy = true;
#else
        const bool legacy = false;
#endif
        ExePath = Environment.ProcessPath ?? "";
        // Single-file apps have no assembly location on disk.
        var singleFile = string.IsNullOrEmpty(typeof(UpdateViewModel).Assembly.Location);
        Kind = UpdateService.DetectKind(Path.GetDirectoryName(ExePath) ?? "", legacy, singleFile);
        checkOnStartup = state.Host.Settings.CheckUpdatesOnStartup;
        includePreReleases = state.Host.Settings.IncludePreReleaseUpdates;
        VersionText = $"Versión {Current}" + (legacy ? " (Windows 8.1)" : "");
    }

    public AppVersion Current { get; }
    public InstallKind Kind { get; }
    public string ExePath { get; }
    public string VersionText { get; }

    [ObservableProperty] private bool available;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private double progress;
    [ObservableProperty] private string headline = "";
    [ObservableProperty] private string notes = "";
    [ObservableProperty] private string status = "";
    [ObservableProperty] private bool checkOnStartup;
    [ObservableProperty] private bool includePreReleases;

    partial void OnCheckOnStartupChanged(bool value) =>
        _state.Host.SaveSettings(_state.Host.Settings with { CheckUpdatesOnStartup = value });

    partial void OnIncludePreReleasesChanged(bool value) =>
        _state.Host.SaveSettings(_state.Host.Settings with { IncludePreReleaseUpdates = value });

    /// <summary>Quiet check at startup: only speaks up when there is something new.</summary>
    public async Task CheckOnStartupAsync()
    {
        if (!CheckOnStartup) return;
        await Task.Delay(TimeSpan.FromSeconds(3));
        await CheckCoreAsync(quiet: true);
    }

    [RelayCommand]
    private Task CheckAsync() => CheckCoreAsync(quiet: false);

    private async Task CheckCoreAsync(bool quiet)
    {
        if (Busy) return;
        Busy = true;
        Status = "Buscando actualizaciones…";
        try
        {
            _check = await _state.Host.Updates.CheckAsync(Current, Kind, IncludePreReleases);
            if (_check.UpdateAvailable)
            {
                var r = _check.Latest!;
                Available = true;
                Headline = $"TUSA64 {r.Version} disponible (tienes {Current})" + (r.PreRelease ? " · versión de prueba" : "");
                Notes = string.IsNullOrWhiteSpace(r.Notes) ? "(sin notas de versión)" : r.Notes.Trim();
                Status = Kind == InstallKind.Development ? "Copia de desarrollo: actualiza con git." : $"Se descargará {_check.Asset!.Name} y se comprobará su SHA-256.";
                _state.Notify($"Hay una nueva versión de TUSA64: {r.Version}. Pulsa 'Actualizar ahora' en la barra superior.", NotifyLevel.Success);
            }
            else
            {
                Available = false;
                Status = _check.Problem ?? $"Tienes la última versión ({Current}).";
                if (!quiet) _state.Notify(Status, NotifyLevel.Info);
            }
        }
        catch (Exception ex)
        {
            Status = "No se pudo comprobar: " + ex.Message;
            if (!quiet) _state.Notify(Status, NotifyLevel.Warning);
            else _state.Log.Warn("Update check failed: " + ex.Message);
        }
        finally { Busy = false; }
    }

    [RelayCommand]
    private void OpenReleasePage() =>
        Dialogs.OpenInShell(_check?.Latest?.HtmlUrl is { Length: > 0 } url ? url : UpdateService.ReleasesPage);

    [RelayCommand]
    private void Later() => Available = false;

    [RelayCommand]
    private async Task InstallAsync()
    {
        if (_check is not { UpdateAvailable: true } check || Busy) return;
        if (Kind == InstallKind.Development) { Dialogs.Error("Actualizar", "Esta copia se ejecuta desde una compilación; actualiza con git."); return; }
        if (_state.Session.Engine is not null &&
            !Dialogs.Confirm("Actualizar", "AutoStop está vigilando una run. TUSA64 se cerrará para actualizarse. ¿Continuar?"))
            return;
        if (!Dialogs.Confirm("Actualizar TUSA64",
                $"Se instalará TUSA64 {check.Latest!.Version}.\n\n• Se descarga {check.Asset!.Name} de GitHub y se comprueba su SHA-256.\n• Tus perfiles, copias de seguridad y registros no se tocan.\n• TUSA64 se cerrará y volverá a abrirse solo.\n\n¿Continuar?"))
            return;
        Busy = true;
        Progress = 0;
        Status = "Descargando…";
        try
        {
            var p = new Progress<double>(v => Progress = v * 100);
            var file = await _state.Host.Updates.DownloadAsync(check, Kind, p);
            Status = "Verificado. Preparando la actualización…";
            var appDir = Path.GetDirectoryName(ExePath)!;
            var start = await Task.Run(() => _state.Host.Updates.PrepareApply(file, Kind, appDir, ExePath, Environment.ProcessId));
            _state.Log.Info($"Applying update {check.Latest.Version} ({Kind}) with {start.FileName}");
            Process.Start(start);
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            Status = "La actualización falló: " + ex.Message;
            _state.Notify(Status, NotifyLevel.Error);
        }
        finally { Busy = false; }
    }
}
