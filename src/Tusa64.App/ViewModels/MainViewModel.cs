using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tusa64.App.Infrastructure;
using Tusa64.AutoStop.Engine;
using Tusa64.Input.Model;
using Tusa64.LiveSplit;
using Tusa64.Project64;

namespace Tusa64.App.ViewModels;

/// <summary>A small status pill in the header bar.</summary>
public sealed partial class StatusChip : ObservableObject
{
    public StatusChip(string label) => Label = label;
    public string Label { get; }
    [ObservableProperty] private string value = "—";
    [ObservableProperty] private StatusLevel level = StatusLevel.Neutral;

    public void Set(string v, StatusLevel l) { Value = v; Level = l; }
}

public sealed record NavItem(string Title, string Glyph, PageViewModel Page);

public abstract partial class PageViewModel : ObservableObject
{
    protected PageViewModel(AppState state) => State = state;
    public AppState State { get; }
    public abstract string Title { get; }
    /// <summary>Called whenever the page becomes visible.</summary>
    public virtual void OnShown() { }
    /// <summary>Called when the user navigates away.</summary>
    public virtual void OnHidden() { }
}

public sealed partial class MainViewModel : ObservableObject
{
    private readonly DispatcherTimer _timer;
    private bool _ticking;
    private int _tickCount;

    public MainViewModel(AppState state)
    {
        State = state;
        Updates = new UpdateViewModel(state);
        Dashboard = new DashboardViewModel(state, this);
        Wizard = new WizardViewModel(state, this);
        Nav = new ObservableCollection<NavItem>
        {
            new("Panel", "", Dashboard),
            new("Configurar todo", "", Wizard),
            new("Juegos y categorías", "", new GamesViewModel(state)),
            new("Project64", "", new Project64ViewModel(state)),
            new("LiveSplit", "", new LiveSplitViewModel(state)),
            new("Controles", "", new ControlsViewModel(state)),
            new("AutoStop", "", new AutoStopViewModel(state)),
            new("Perfiles y registros", "", new ProfilesViewModel(state)),
        };
        selectedNav = Nav[0];
        Dashboard.OnShown();

        state.Notified += n =>
        {
            LastNotification = n;
            ShowNotification = true;
        };
        state.Session.RunFinished += f => state.Notify(
            f.TimerStopped ? $"¡Run terminada! {f.Detail}" : $"Fin detectado ({f.Outcome}): {f.Detail}",
            f.TimerStopped ? NotifyLevel.Success : NotifyLevel.Warning);

        _timer = new DispatcherTimer(DispatcherPriority.Background, state.Dispatcher) { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += async (_, _) => await RefreshStatusAsync();
        _timer.Start();
    }

    public AppState State { get; }
    public UpdateViewModel Updates { get; }
    public DashboardViewModel Dashboard { get; }
    public WizardViewModel Wizard { get; }
    public ObservableCollection<NavItem> Nav { get; }

    public StatusChip Project64Chip { get; } = new("Project64");
    public StatusChip LiveSplitChip { get; } = new("LiveSplit");
    public StatusChip GameChip { get; } = new("Juego");
    public StatusChip CategoryChip { get; } = new("Categoría");
    public StatusChip ControllerChip { get; } = new("Mando");
    public StatusChip TimerChip { get; } = new("Timer");
    public StatusChip AutoStopChip { get; } = new("AutoStop");

    [ObservableProperty] private NavItem selectedNav;
    [ObservableProperty] private Notification? lastNotification;
    [ObservableProperty] private bool showNotification;

    /// <summary>Latest LiveSplit status (shared with pages).</summary>
    public LiveSplitStatus? LiveSplitStatus { get; private set; }
    public bool Project64Running { get; private set; }
    public bool ControllerConnected { get; private set; }

    partial void OnSelectedNavChanged(NavItem? oldValue, NavItem newValue)
    {
        oldValue?.Page.OnHidden();
        newValue?.Page.OnShown();
    }

    public void Navigate(PageViewModel page)
    {
        var item = Nav.FirstOrDefault(n => n.Page == page);
        if (item is not null) SelectedNav = item;
    }

    public void Navigate<T>() where T : PageViewModel
    {
        var item = Nav.FirstOrDefault(n => n.Page is T);
        if (item is not null) SelectedNav = item;
    }

    [RelayCommand]
    private void DismissNotification() => ShowNotification = false;

    public async Task RefreshStatusAsync()
    {
        if (_ticking) return;
        _ticking = true;
        try
        {
            _tickCount++;
            var profile = State.ActiveProfile;
            var game = profile is null ? null : State.Host.Games.Find(profile.GameId);
            GameChip.Set(game?.Name ?? "Sin perfil", game is null ? StatusLevel.Neutral : StatusLevel.Ok);
            var cat = game?.Categories.FirstOrDefault(c => c.Id == profile!.CategoryId);
            CategoryChip.Set(cat is null ? "—" : $"{cat.Name} [{profile!.VersionId}]", cat is null ? StatusLevel.Neutral : StatusLevel.Ok);

            var (pjRunning, lsRunning) = await Task.Run(() => (Project64Installation.IsRunning(), LiveSplitInstallation.IsRunning()));
            Project64Running = pjRunning;
            Project64Chip.Set(pjRunning ? "Abierto" : "Cerrado", pjRunning ? StatusLevel.Ok : StatusLevel.Neutral);

            if (lsRunning || State.Host.LiveSplit.IsConnected)
            {
                var st = await State.Host.LiveSplit.GetStatusAsync();
                LiveSplitStatus = st;
                LiveSplitChip.Set(st.Connected ? "Conectado" : "Abierto, sin servidor", st.Connected ? StatusLevel.Ok : StatusLevel.Warning);
                TimerChip.Set(st.Connected ? PhaseText(st.Phase) : "—",
                    st.Phase switch
                    {
                        LiveSplitPhase.Running => StatusLevel.Active,
                        LiveSplitPhase.Ended => StatusLevel.Ok,
                        LiveSplitPhase.Paused => StatusLevel.Warning,
                        _ => StatusLevel.Neutral,
                    });
            }
            else
            {
                LiveSplitStatus = null;
                LiveSplitChip.Set("Cerrado", StatusLevel.Neutral);
                TimerChip.Set("—", StatusLevel.Neutral);
            }

            if (_tickCount % 3 == 1) RefreshController(profile);

            var engine = State.Session.Engine;
            if (engine is null) AutoStopChip.Set("Detenido", StatusLevel.Neutral);
            else
            {
                var s = engine.Snapshot;
                AutoStopChip.Set(EngineText(s.Status), s.Status switch
                {
                    EngineStatus.Monitoring or EngineStatus.Armed or EngineStatus.Confirming => StatusLevel.Active,
                    EngineStatus.Finished => StatusLevel.Ok,
                    EngineStatus.InvalidGame or EngineStatus.Error => StatusLevel.Error,
                    _ => StatusLevel.Warning,
                });
            }
            Dashboard.RefreshFromMain();
        }
        catch (Exception ex)
        {
            State.Log.Debug("Status refresh failed: " + ex.Message);
        }
        finally { _ticking = false; }
    }

    private void RefreshController(Tusa64.Profiles.SpeedrunProfile? profile)
    {
        if (profile is null) { ControllerChip.Set("—", StatusLevel.Neutral); return; }
        var c = profile.Controller;
        if (c.Family == ControllerFamily.Keyboard)
        {
            ControllerConnected = true;
            ControllerChip.Set("Teclado", StatusLevel.Ok);
            return;
        }
        var devices = State.Devices?.EnumerateDevices() ?? Array.Empty<Tusa64.Input.Windows.InputDeviceInfo>();
        var dev = c.DeviceInstanceGuid is Guid g ? devices.FirstOrDefault(d => d.InstanceGuid == g) : null;
        ControllerConnected = dev is not null;
        if (dev is not null) ControllerChip.Set(dev.Name, StatusLevel.Ok);
        else if (devices.Count > 0) ControllerChip.Set($"{ControllerIdentification.DisplayName(c.Family)} no conectado", StatusLevel.Warning);
        else ControllerChip.Set("Ninguno conectado", StatusLevel.Error);
    }

    public static string PhaseText(LiveSplitPhase p) => p switch
    {
        LiveSplitPhase.NotRunning => "Parado",
        LiveSplitPhase.Running => "En marcha",
        LiveSplitPhase.Ended => "Terminado",
        LiveSplitPhase.Paused => "En pausa",
        _ => "Desconocido",
    };

    public static string EngineText(EngineStatus s) => s switch
    {
        EngineStatus.Stopped => "Detenido",
        EngineStatus.WaitingForEmulator => "Esperando emulador",
        EngineStatus.WaitingForTimer => "Esperando timer",
        EngineStatus.Monitoring => "Vigilando",
        EngineStatus.Armed => "Armado",
        EngineStatus.Confirming => "Confirmando",
        EngineStatus.Finished => "Run terminada",
        EngineStatus.InvalidGame => "Juego/versión no válido",
        EngineStatus.Error => "Error",
        _ => s.ToString(),
    };
}
