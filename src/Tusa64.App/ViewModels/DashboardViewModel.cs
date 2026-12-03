using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tusa64.Core;

namespace Tusa64.App.ViewModels;

public sealed partial class DashboardViewModel : PageViewModel
{
    private readonly MainViewModel _main;

    public DashboardViewModel(AppState state, MainViewModel main) : base(state)
    {
        _main = main;
        state.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AppState.ActiveProfile)) UpdateProfileSummary(); };
        UpdateProfileSummary();
    }

    public override string Title => "Panel";
    public MainViewModel Main => _main;

    [ObservableProperty] private string profileName = "Ningún perfil activo";
    [ObservableProperty] private string profileDetails = "Usa 'Configurar todo' para crear uno en tres pasos.";
    [ObservableProperty] private bool hasProfile;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private string autoStopDetail = "";
    [ObservableProperty] private bool autoStopRunning;

    public ObservableCollection<CheckResult> Checks { get; } = new();

    public override void OnShown()
    {
        UpdateProfileSummary();
        if (HasProfile && Checks.Count == 0) _ = VerifyAsync();
    }

    public void RefreshFromMain()
    {
        var engine = State.Session.Engine;
        AutoStopRunning = engine is not null;
        AutoStopDetail = engine is null ? "AutoStop detenido." : $"{MainViewModel.EngineText(engine.Snapshot.Status)} — {engine.Snapshot.Detail}";
    }

    private void UpdateProfileSummary()
    {
        var p = State.ActiveProfile;
        HasProfile = p is not null;
        if (p is null)
        {
            ProfileName = "Ningún perfil activo";
            ProfileDetails = "Usa 'Configurar todo' para crear uno en tres pasos.";
            return;
        }
        var game = State.Host.Games.Find(p.GameId);
        var cat = game?.Categories.FirstOrDefault(c => c.Id == p.CategoryId);
        ProfileName = p.Name;
        ProfileDetails = $"{game?.Name ?? p.GameId} · {cat?.Name ?? p.CategoryId} · versión {p.VersionId} · mando: {p.Controller.Name}" +
                         (string.IsNullOrEmpty(p.RecommendedProject64) ? "" : $" · Project64 recomendado: {p.RecommendedProject64}");
        Checks.Clear();
    }

    [RelayCommand]
    private void ConfigureEverything() => _main.Navigate(_main.Wizard);

    [RelayCommand]
    private async Task VerifyAsync()
    {
        var p = State.ActiveProfile;
        if (p is null) return;
        Busy = true;
        await State.RunSafeAsync("Verificación", async () =>
        {
            var plan = await State.Configure.PlanAsync(p);
            Checks.Clear();
            foreach (var c in plan.Checks) Checks.Add(c);
            if (plan.FileChanges.Count > 0)
                Checks.Add(CheckResult.Warn("Pendiente", $"{plan.FileChanges.Count} archivo(s) por actualizar: ejecuta 'Configurar todo'."));
        });
        Busy = false;
    }

    [RelayCommand]
    private async Task StartSessionAsync()
    {
        var p = State.ActiveProfile;
        if (p is null) return;
        Busy = true;
        await State.RunSafeAsync("Iniciar sesión", async () =>
        {
            if (!await SessionActions.StartSessionAsync(State, p)) await VerifyAsync();
        });
        Busy = false;
    }

    [RelayCommand]
    private async Task StopAutoStopAsync()
    {
        await State.RunSafeAsync("Detener AutoStop", () => State.Session.StopAutoStopAsync());
        RefreshFromMain();
    }
}
