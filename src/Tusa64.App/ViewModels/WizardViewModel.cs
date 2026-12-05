using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tusa64.App.Infrastructure;
using Tusa64.Core;
using Tusa64.Input.Model;
using Tusa64.LiveSplit;
using Tusa64.Profiles;
using Tusa64.Project64;
using Tusa64.Services;

namespace Tusa64.App.ViewModels;

public sealed record ControllerOption(string Display, string Detail, ControllerChoice Choice, bool Detected);

public sealed record FileChangeView(string Description, string FilePath, string Preview);

/// <summary>"Configurar todo": game → category/region → controller → plan → apply → verify → play.</summary>
public sealed partial class WizardViewModel : PageViewModel
{
    private readonly MainViewModel _main;
    private ConfigurationPlan? _plan;

    public WizardViewModel(AppState state, MainViewModel main) : base(state)
    {
        _main = main;
        foreach (var g in state.Host.Games.Games) Games.Add(g);
        selectedGame = Games.FirstOrDefault();
        project64Directory = state.Host.Settings.Project64Directory;
        liveSplitDirectory = state.Host.Settings.LiveSplitDirectory;
        OnSelectedGameChanged(selectedGame);
    }

    public override string Title => "Configurar todo";

    public ObservableCollection<GameDefinition> Games { get; } = new();
    public ObservableCollection<GameCategory> Categories { get; } = new();
    public ObservableCollection<GameRegion> Regions { get; } = new();
    public ObservableCollection<ControllerOption> Controllers { get; } = new();
    public ObservableCollection<CheckResult> Checks { get; } = new();
    public ObservableCollection<FileChangeView> FileChanges { get; } = new();
    public ObservableCollection<string> Warnings { get; } = new();

    [ObservableProperty] private int step;
    [ObservableProperty] private GameDefinition? selectedGame;
    [ObservableProperty] private GameCategory? selectedCategory;
    [ObservableProperty] private GameRegion? selectedRegion;
    [ObservableProperty] private ControllerOption? selectedController;
    [ObservableProperty] private string romPath = "";
    [ObservableProperty] private string project64Directory = "";
    [ObservableProperty] private string liveSplitDirectory = "";
    [ObservableProperty] private string emulatorNotes = "";
    [ObservableProperty] private bool busy;
    [ObservableProperty] private bool planReady;
    [ObservableProperty] private bool canApply;
    [ObservableProperty] private bool readyToPlay;
    [ObservableProperty] private string summary = "";

    public int StepNumber => Step + 1;
    public bool IsStep0 => Step == 0;
    public bool IsStep1 => Step == 1;
    public bool IsStep2 => Step == 2;
    public bool IsStep3 => Step == 3;

    partial void OnStepChanged(int value)
    {
        OnPropertyChanged(nameof(StepNumber));
        OnPropertyChanged(nameof(IsStep0));
        OnPropertyChanged(nameof(IsStep1));
        OnPropertyChanged(nameof(IsStep2));
        OnPropertyChanged(nameof(IsStep3));
    }

    partial void OnSelectedGameChanged(GameDefinition? value)
    {
        Categories.Clear();
        Regions.Clear();
        if (value is null) return;
        foreach (var c in value.Categories) Categories.Add(c);
        foreach (var r in value.Regions) Regions.Add(r);
        SelectedCategory = Categories.FirstOrDefault();
        SelectedRegion = Regions.FirstOrDefault();
        EmulatorNotes = value.Emulator.Project64Versions.Count > 0
            ? $"Project64 recomendado por el reglamento: {string.Join(", ", value.Emulator.Project64Versions)}. {value.Emulator.Notes}"
            : value.Emulator.Notes;
    }

    public override void OnShown()
    {
        RefreshControllers();
        if (State.ActiveProfile is { } p)
        {
            SelectedGame = Games.FirstOrDefault(g => g.Id == p.GameId) ?? SelectedGame;
            SelectedCategory = Categories.FirstOrDefault(c => c.Id == p.CategoryId) ?? SelectedCategory;
            SelectedRegion = Regions.FirstOrDefault(r => r.VersionId == p.VersionId) ?? SelectedRegion;
            if (string.IsNullOrEmpty(RomPath)) RomPath = p.Project64.RomPath;
        }
    }

    [RelayCommand]
    private void RefreshControllers()
    {
        var previous = SelectedController?.Choice;
        Controllers.Clear();
        try
        {
            foreach (var d in State.Devices?.EnumerateDevices() ?? Array.Empty<Tusa64.Input.Windows.InputDeviceInfo>())
            {
                var fam = d.Family == ControllerFamily.Unknown ? ControllerFamily.Generic : d.Family;
                Controllers.Add(new ControllerOption($"🎮 {d.Name}", $"Conectado · {ControllerIdentification.DisplayName(fam)} · {d.VendorId:X4}:{d.ProductId:X4}",
                    new ControllerChoice(fam, d.Name, d.InstanceGuid, d.VendorId, d.ProductId, d.AxisSlots), true));
            }
        }
        catch (Exception ex) { State.Log.Warn("Controller enumeration failed: " + ex.Message); }

        foreach (var fam in new[] { ControllerFamily.DualShock4, ControllerFamily.DualSense, ControllerFamily.XboxOne, ControllerFamily.Xbox360, ControllerFamily.SwitchPro })
            Controllers.Add(new ControllerOption(ControllerIdentification.DisplayName(fam), "Perfil genérico (conéctalo después y asígnalo en Controles)",
                new ControllerChoice(fam, ControllerIdentification.DisplayName(fam)), false));
        Controllers.Add(new ControllerOption("⌨ Teclado", "Distribución por defecto de Project64 3.0", new ControllerChoice(ControllerFamily.Keyboard, "Teclado"), false));

        SelectedController = Controllers.FirstOrDefault(c => previous is not null && c.Choice.InstanceGuid == previous.InstanceGuid && c.Choice.Family == previous.Family)
                             ?? Controllers.FirstOrDefault();
    }

    [RelayCommand]
    private void Next()
    {
        if (Step == 0 && SelectedGame is null) return;
        if (Step == 1 && (SelectedCategory is null || SelectedRegion is null)) return;
        if (Step == 2)
        {
            _ = BuildPlanAsync();
            return;
        }
        Step = Math.Min(3, Step + 1);
    }

    [RelayCommand]
    private void Back() => Step = Math.Max(0, Step - 1);

    [RelayCommand]
    private void BrowseRom()
    {
        var f = Dialogs.OpenFile("Elige tu ROM (no se modifica)", "ROM de N64|*.z64;*.n64;*.v64|Todos|*.*");
        if (f is not null) RomPath = f;
    }

    [RelayCommand]
    private void BrowseProject64()
    {
        var d = Dialogs.PickFolder("Carpeta de Project64 (contiene Project64.exe)", Project64Directory);
        if (d is null) return;
        if (Project64Installation.FromDirectory(d) is null)
        {
            Dialogs.Error("Project64", "No se encontró Project64.exe en esa carpeta.");
            return;
        }
        Project64Directory = d;
    }

    [RelayCommand]
    private void BrowseLiveSplit()
    {
        var d = Dialogs.PickFolder("Carpeta de LiveSplit (contiene LiveSplit.exe)", LiveSplitDirectory);
        if (d is null) return;
        if (LiveSplitInstallation.FromDirectory(d) is null)
        {
            Dialogs.Error("LiveSplit", "No se encontró LiveSplit.exe en esa carpeta.");
            return;
        }
        LiveSplitDirectory = d;
    }

    private SpeedrunProfile BuildProfile()
    {
        var (profile, warnings) = State.Builder.Build(SelectedGame!.Id, SelectedCategory!.Id, SelectedController!.Choice, SelectedRegion!.VersionId);
        Warnings.Clear();
        foreach (var w in warnings) Warnings.Add(w);

        // Re-use the active profile's identity when it is the same game/category/version/controller family.
        var active = State.ActiveProfile;
        if (active is not null && active.GameId == profile.GameId && active.CategoryId == profile.CategoryId &&
            active.VersionId == profile.VersionId && active.Controller.Family == profile.Controller.Family)
            profile = profile with { Id = active.Id, CreatedAt = active.CreatedAt, LiveSplit = profile.LiveSplit with { LayoutPath = active.LiveSplit.LayoutPath, SplitsPath = active.LiveSplit.SplitsPath } };

        return profile with { Project64 = profile.Project64 with { InstallDirectory = Project64Directory ?? "", RomPath = RomPath ?? "" } };
    }

    [RelayCommand]
    private async Task BuildPlanAsync()
    {
        if (SelectedGame is null || SelectedCategory is null || SelectedRegion is null || SelectedController is null) return;
        Busy = true;
        PlanReady = false;
        ReadyToPlay = false;
        await State.RunSafeAsync("Preparar plan", async () =>
        {
            State.Host.SaveSettings(State.Host.Settings with { Project64Directory = Project64Directory ?? "", LiveSplitDirectory = LiveSplitDirectory ?? "" });
            var profile = BuildProfile();
            _plan = await State.Configure.PlanAsync(profile);
            ShowChecks(_plan.Checks);
            FileChanges.Clear();
            foreach (var f in _plan.FileChanges)
                FileChanges.Add(new FileChangeView(f.Description, f.FilePath, string.Join(Environment.NewLine, f.Preview)));
            CanApply = !_plan.HasErrors;
            PlanReady = true;
            Summary = _plan.HasErrors
                ? "Hay problemas que impiden continuar. Corrígelos (botones de arriba o las otras secciones) y vuelve a preparar el plan."
                : FileChanges.Count == 0
                    ? "Todo está ya configurado. Pulsa 'Aplicar y verificar' para comprobarlo y guardar el perfil."
                    : _plan.FileChanges.Any(f => f.IsRegistry)
                        ? $"Se modificarán {FileChanges.Count} elemento(s) (archivos y valores del registro de Project64 1.6). Antes se hará una copia de seguridad restaurable de cada uno."
                        : $"Se modificarán {FileChanges.Count} archivo(s). Antes se hará una copia de seguridad de cada uno.";
            Step = 3;
        });
        Busy = false;
    }

    private void ShowChecks(IEnumerable<CheckResult> checks)
    {
        Checks.Clear();
        foreach (var c in checks) Checks.Add(c);
    }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (_plan is null) return;
        if (_plan.FileChanges.Count > 0 && State.Host.Settings.ConfirmBeforeModifying)
        {
            var list = string.Join(Environment.NewLine, _plan.FileChanges.Select(f => $"• {f.Description}: {f.FilePath}"));
            if (!Dialogs.Confirm("Confirmar cambios", $"TUSA64 va a modificar:\n\n{list}\n\nSe creará una copia de seguridad restaurable antes de escribir. ¿Continuar?"))
                return;
        }
        Busy = true;
        await State.RunSafeAsync("Aplicar configuración", async () =>
        {
            var outcome = await State.Configure.ApplyAsync(_plan);
            ShowChecks(outcome.Checks);
            if (!outcome.Ready)
            {
                Summary = "La verificación ha fallado; revisa los puntos en rojo." + (outcome.BackupId is null ? "" : $" Copia de seguridad: {outcome.BackupId}.");
                ReadyToPlay = false;
                return;
            }
            var profile = _plan.Profile with { LiveSplit = _plan.Profile.LiveSplit with { SplitsPath = _plan.SplitsPath } };
            var saved = State.SaveProfile(profile);
            State.SetActive(saved);
            FileChanges.Clear();
            CanApply = false;
            ReadyToPlay = true;
            _plan = await State.Configure.PlanAsync(saved);
            Summary = "✔ Todo listo y verificado. Ya puedes jugar." + (outcome.BackupId is null ? "" : $" (Copia de seguridad: {outcome.BackupId})");
            State.Notify("Configuración aplicada y verificada.", NotifyLevel.Success);
        });
        Busy = false;
    }

    [RelayCommand]
    private async Task PlayAsync()
    {
        if (State.ActiveProfile is null) return;
        Busy = true;
        await State.RunSafeAsync("Jugar", async () =>
        {
            if (await SessionActions.StartSessionAsync(State, State.ActiveProfile, _plan))
                _main.Navigate(_main.Dashboard);
        });
        Busy = false;
    }

    [RelayCommand]
    private void Restart()
    {
        Step = 0;
        PlanReady = false;
        ReadyToPlay = false;
        Checks.Clear();
        FileChanges.Clear();
        Warnings.Clear();
    }
}
