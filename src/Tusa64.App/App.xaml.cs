using System.Windows;
using System.Windows.Threading;
using Tusa64.App.ViewModels;
using Tusa64.Core.IO;
using Tusa64.Core.Logging;
using Tusa64.Services;

namespace Tusa64.App;

public partial class App : Application
{
    private AppState? _state;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandled;
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            _state?.Host.Logger.Error("Unobserved task exception", args.Exception);
            args.SetObserved();
        };

        AppHost host;
        try
        {
            host = new AppHost(AppPaths.CreateDefault());
        }
        catch (Exception ex)
        {
            MessageBox.Show("No se pudo iniciar TUSA64:\n\n" + ex.Message, "TUSA64", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }
        host.Logger.Info($"TUSA64 {typeof(App).Assembly.GetName().Version} started. Data: {host.Paths.Root}");
        _state = new AppState(host, Dispatcher);
        var window = new MainWindow { DataContext = new MainViewModel(_state) };
        MainWindow = window;
        window.Show();
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _state?.Host.Logger.Error("Unhandled UI exception", e.Exception);
        _state?.Notify("Error inesperado: " + e.Exception.Message, NotifyLevel.Error);
        e.Handled = true;
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_state is not null)
        {
            try { await _state.DisposeAsync(); } catch { }
        }
        base.OnExit(e);
    }
}
