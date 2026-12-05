using System.Collections.ObjectModel;
using System.IO.Compression;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tusa64.App.Infrastructure;
using Tusa64.Core.Backup;
using Tusa64.Core.Logging;
using Tusa64.Profiles;

namespace Tusa64.App.ViewModels;

public sealed partial class ProfilesViewModel : PageViewModel
{
    private readonly List<LogEntry> _allLogs = new();

    public ProfilesViewModel(AppState state) : base(state)
    {
        state.ProfilesChanged += () => state.Dispatcher.BeginInvoke(ReloadProfiles);
        state.Host.MemoryLog.EntryWritten += e => state.Dispatcher.BeginInvoke(() =>
        {
            _allLogs.Add(e);
            if (_allLogs.Count > 5000) _allLogs.RemoveAt(0);
            if (Matches(e)) { Logs.Add(e); if (Logs.Count > 2000) Logs.RemoveAt(0); }
        });
        _allLogs.AddRange(state.Host.MemoryLog.Snapshot());
        ApplyLogFilter();
    }

    public override string Title => "Perfiles y registros";

    public ObservableCollection<SpeedrunProfile> Profiles { get; } = new();
    public ObservableCollection<BackupSet> Backups { get; } = new();
    public ObservableCollection<LogEntry> Logs { get; } = new();
    public IReadOnlyList<LogLevel> Levels { get; } = new[] { LogLevel.Debug, LogLevel.Info, LogLevel.Warning, LogLevel.Error };

    [ObservableProperty] private SpeedrunProfile? selectedProfile;
    [ObservableProperty] private BackupSet? selectedBackup;
    [ObservableProperty] private string renameText = "";
    [ObservableProperty] private LogLevel minLevel = LogLevel.Info;
    [ObservableProperty] private string logFilter = "";
    [ObservableProperty] private string backupDetails = "";

    public override void OnShown()
    {
        ReloadProfiles();
        ReloadBackups();
    }

    private void ReloadProfiles()
    {
        var keep = SelectedProfile?.Id ?? State.ActiveProfile?.Id;
        Profiles.Clear();
        State.RunSafe("Perfiles", () => { foreach (var p in State.Host.Profiles.List()) Profiles.Add(p); });
        SelectedProfile = Profiles.FirstOrDefault(p => p.Id == keep) ?? Profiles.FirstOrDefault();
    }

    partial void OnSelectedProfileChanged(SpeedrunProfile? value) => RenameText = value?.Name ?? "";

    [RelayCommand]
    private void Activate()
    {
        if (SelectedProfile is null) return;
        State.SetActive(SelectedProfile);
        State.Notify($"Perfil activo: {SelectedProfile.Name}", NotifyLevel.Success);
    }

    [RelayCommand]
    private void Rename()
    {
        if (SelectedProfile is null || string.IsNullOrWhiteSpace(RenameText)) return;
        State.SaveProfile(SelectedProfile with { Name = RenameText.Trim() });
    }

    [RelayCommand]
    private void Duplicate()
    {
        if (SelectedProfile is null) return;
        State.RunSafe("Duplicar perfil", () =>
        {
            var copy = State.Host.Profiles.Duplicate(SelectedProfile.Id, SelectedProfile.Name + " (copia)");
            State.RaiseProfilesChanged();
            SelectedProfile = copy;
        });
    }

    [RelayCommand]
    private void Delete()
    {
        var p = SelectedProfile;
        if (p is null || !Dialogs.Confirm("Eliminar perfil", $"¿Eliminar el perfil '{p.Name}'? (No toca Project64, LiveSplit ni tus splits)")) return;
        State.RunSafe("Eliminar perfil", () =>
        {
            State.Host.Profiles.Delete(p.Id);
            if (State.ActiveProfile?.Id == p.Id) State.SetActive(null);
            ReloadProfiles();
        });
    }

    [RelayCommand]
    private void Export()
    {
        var p = SelectedProfile;
        if (p is null) return;
        var f = Dialogs.SaveFile("Exportar perfil", "Perfil TUSA64|*" + ProfileStore.ExportExtension, p.Name + ProfileStore.ExportExtension);
        if (f is null) return;
        State.RunSafe("Exportar perfil", () =>
        {
            State.Host.Profiles.Export(p, f);
            State.Notify("Perfil exportado (sin rutas de tu equipo).", NotifyLevel.Success);
        });
    }

    [RelayCommand]
    private void Import()
    {
        var f = Dialogs.OpenFile("Importar perfil", "Perfil TUSA64|*.json");
        if (f is null) return;
        State.RunSafe("Importar perfil", () =>
        {
            var p = State.Host.Profiles.Import(f);
            var problems = p.Validate(State.Host.Games).ToList();
            ReloadProfiles();
            SelectedProfile = Profiles.FirstOrDefault(x => x.Id == p.Id);
            State.Notify(problems.Count == 0 ? $"Perfil '{p.Name}' importado." : $"Perfil importado con avisos: {string.Join("; ", problems)}",
                problems.Count == 0 ? NotifyLevel.Success : NotifyLevel.Warning);
        });
    }

    // ---- backups ----

    [RelayCommand]
    private void ReloadBackups()
    {
        Backups.Clear();
        State.RunSafe("Copias de seguridad", () => { foreach (var b in State.Host.Backups.List()) Backups.Add(b); });
    }

    partial void OnSelectedBackupChanged(BackupSet? value) =>
        BackupDetails = value is null ? "" : string.Join(Environment.NewLine,
            value.Entries.Select(e => (e.Existed ? "• " : "• (no existía) ") + e.OriginalPath)
                .Concat(value.Registry.Select(r => $"• Registro HKCU\\{r.SubKey} ▸ {r.Name} = {(r.Value is null ? "(no existía)" : r.Value.ToString())}")));

    [RelayCommand]
    private void RestoreBackup()
    {
        var b = SelectedBackup;
        if (b is null) return;
        if (Tusa64.Project64.Project64Installation.IsRunning() || Tusa64.LiveSplit.LiveSplitInstallation.IsRunning())
        {
            Dialogs.Error("Restaurar", "Cierra Project64 y LiveSplit antes de restaurar (reescriben su configuración al salir).");
            return;
        }
        if (!Dialogs.Confirm("Restaurar copia", $"Restaurar '{b.Label}' ({b.CreatedAt:g})?\n\n{BackupDetails}\n\nLos archivos que no existían antes se eliminarán.")) return;
        State.RunSafe("Restaurar copia", () =>
        {
            State.Host.Backups.Restore(b);
            State.Notify("Copia restaurada y verificada (SHA-256).", NotifyLevel.Success);
        });
    }

    [RelayCommand]
    private void OpenBackupsFolder()
    {
        Directory.CreateDirectory(State.Host.Paths.Backups);
        Dialogs.OpenInShell(State.Host.Paths.Backups);
    }

    // ---- logs & diagnostics ----

    partial void OnMinLevelChanged(LogLevel value) => ApplyLogFilter();
    partial void OnLogFilterChanged(string value) => ApplyLogFilter();

    private bool Matches(LogEntry e) =>
        e.Level >= MinLevel &&
        (string.IsNullOrWhiteSpace(LogFilter) || e.Message.Contains(LogFilter, StringComparison.OrdinalIgnoreCase) || e.Category.Contains(LogFilter, StringComparison.OrdinalIgnoreCase));

    private void ApplyLogFilter()
    {
        Logs.Clear();
        foreach (var e in _allLogs.Where(Matches).TakeLast(2000)) Logs.Add(e);
    }

    [RelayCommand]
    private void OpenLogsFolder()
    {
        Directory.CreateDirectory(State.Host.Paths.Logs);
        Dialogs.OpenInShell(State.Host.Paths.Logs);
    }

    [RelayCommand]
    private void ExportDiagnostics()
    {
        var f = Dialogs.SaveFile("Exportar diagnóstico", "Zip|*.zip", $"tusa64-diagnostico-{DateTime.Now:yyyyMMdd-HHmm}.zip");
        if (f is null) return;
        State.RunSafe("Exportar diagnóstico", () =>
        {
            if (File.Exists(f)) File.Delete(f);
            using var zip = ZipFile.Open(f, ZipArchiveMode.Create);
            var sb = new StringBuilder();
            sb.AppendLine($"TUSA64 {typeof(ProfilesViewModel).Assembly.GetName().Version}");
            sb.AppendLine($"OS: {Environment.OSVersion} · .NET {Environment.Version} · {(Environment.Is64BitProcess ? "x64" : "x86")}");
            sb.AppendLine($"Datos: {State.Host.Paths.Root}");
            sb.AppendLine($"Project64 abierto: {Tusa64.Project64.Project64Installation.IsRunning()} · LiveSplit abierto: {Tusa64.LiveSplit.LiveSplitInstallation.IsRunning()}");
            sb.AppendLine("Módulos: " + string.Join(", ", State.Host.Detectors.Modules.Select(m => $"{m.Module.GameId} v{m.Module.ModuleVersion} ({m.Origin})")));
            foreach (var e in State.Host.Detectors.LoadErrors) sb.AppendLine("Error de módulo: " + e);
            if (State.Session.Engine is { } eng) sb.AppendLine($"AutoStop: {eng.Snapshot}");
            Write(zip, "system.txt", sb.ToString());
            if (State.ActiveProfile is { } p)
            {
                var tmp = Path.Combine(Path.GetTempPath(), $"tusa64-profile-{Guid.NewGuid():N}.json");
                State.Host.Profiles.Export(p, tmp); // strips machine paths
                zip.CreateEntryFromFile(tmp, "active-profile.json");
                File.Delete(tmp);
            }
            Write(zip, "log.txt", string.Join(Environment.NewLine, State.Host.MemoryLog.Snapshot().Select(e => e.ToString())));
            State.Notify("Diagnóstico exportado. Revisa su contenido antes de compartirlo.", NotifyLevel.Success);
        });
    }

    private static void Write(ZipArchive zip, string name, string content)
    {
        using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        w.Write(content);
    }
}
