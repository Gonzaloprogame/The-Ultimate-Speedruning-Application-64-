using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Tusa64.Core.Logging;
using Tusa64.Input.Windows;
using Tusa64.Profiles;
using Tusa64.Services;

namespace Tusa64.App.ViewModels;

public enum NotifyLevel { Info, Success, Warning, Error }

public sealed record Notification(DateTime Time, NotifyLevel Level, string Message);

/// <summary>Shared application state: services, the active profile and notifications.</summary>
public sealed partial class AppState : ObservableObject, IAsyncDisposable
{
    public AppState(AppHost host, Dispatcher dispatcher)
    {
        Host = host;
        Dispatcher = dispatcher;
        Log = host.Logger.ForCategory("UI");
        Session = new SessionService(host);
        Builder = new QuickProfileBuilder(host.Games, host.ControllerDb);
        Configure = new ConfigureEverythingService(host, new SystemProbe());
        if (!string.IsNullOrEmpty(host.Settings.LastProfileId))
            activeProfile = host.Profiles.Get(host.Settings.LastProfileId);
    }

    public AppHost Host { get; }
    public Dispatcher Dispatcher { get; }
    public ILogger Log { get; }
    public SessionService Session { get; }
    public QuickProfileBuilder Builder { get; }
    public ConfigureEverythingService Configure { get; }

    /// <summary>DirectInput provider, created once the main window has a handle.</summary>
    public IInputDeviceProvider? Devices { get; set; }

    [ObservableProperty]
    private SpeedrunProfile? activeProfile;

    public ObservableCollection<Notification> Notifications { get; } = new();
    public event Action<Notification>? Notified;
    public event Action? ProfilesChanged;

    public void Notify(string message, NotifyLevel level = NotifyLevel.Info)
    {
        var n = new Notification(DateTime.Now, level, message);
        void Add()
        {
            Notifications.Insert(0, n);
            while (Notifications.Count > 50) Notifications.RemoveAt(Notifications.Count - 1);
            Notified?.Invoke(n);
        }
        if (Dispatcher.CheckAccess()) Add(); else Dispatcher.BeginInvoke(Add);
        if (level == NotifyLevel.Error) Log.Error(message);
        else if (level == NotifyLevel.Warning) Log.Warn(message);
        else Log.Info(message);
    }

    public void SetActive(SpeedrunProfile? profile)
    {
        ActiveProfile = profile;
        Host.SaveSettings(Host.Settings with { LastProfileId = profile?.Id ?? "" });
    }

    public SpeedrunProfile SaveProfile(SpeedrunProfile profile)
    {
        var saved = Host.Profiles.Save(profile);
        if (ActiveProfile is null || ActiveProfile.Id == saved.Id) ActiveProfile = saved;
        ProfilesChanged?.Invoke();
        return saved;
    }

    public void RaiseProfilesChanged() => ProfilesChanged?.Invoke();

    /// <summary>Run an async UI action, reporting failures as notifications instead of crashing.</summary>
    public async Task RunSafeAsync(string what, Func<Task> action)
    {
        try { await action(); }
        catch (Exception ex)
        {
            Log.Error($"{what} failed", ex);
            Notify($"{what}: {ex.Message}", NotifyLevel.Error);
        }
    }

    public void RunSafe(string what, Action action)
    {
        try { action(); }
        catch (Exception ex)
        {
            Log.Error($"{what} failed", ex);
            Notify($"{what}: {ex.Message}", NotifyLevel.Error);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Session.DisposeAsync();
        Devices?.Dispose();
        await Host.DisposeAsync();
    }
}
