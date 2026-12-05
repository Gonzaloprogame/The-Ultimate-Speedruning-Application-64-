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
    private bool _smoke;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _smoke = e.Args.Contains("--smoke-test", StringComparer.OrdinalIgnoreCase);
        if (_smoke) SmokeTest.Install();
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
            if (!_smoke) MessageBox.Show("No se pudo iniciar TUSA64:\n\n" + ex.Message, "TUSA64", MessageBoxButton.OK, MessageBoxImage.Error);
            Console.Error.WriteLine(ex);
            Shutdown(1);
            return;
        }
        host.Logger.Info($"TUSA64 {typeof(App).Assembly.GetName().Version} started. Data: {host.Paths.Root}");
        _state = new AppState(host, Dispatcher);
        var vm = new MainViewModel(_state);
        var window = new MainWindow { DataContext = vm };
        MainWindow = window;
        if (_smoke) window.ContentRendered += (_, _) => SmokeTest.Run(window, vm, _state);
        var shotIndex = Array.FindIndex(e.Args, a => a.Equals("--screenshots", StringComparison.OrdinalIgnoreCase));
        if (shotIndex >= 0 && shotIndex + 1 < e.Args.Length)
        {
            var lsIndex = Array.FindIndex(e.Args, a => a.Equals("--livesplit", StringComparison.OrdinalIgnoreCase));
            var lsDir = lsIndex >= 0 && lsIndex + 1 < e.Args.Length ? e.Args[lsIndex + 1] : null;
            window.Width = 1440;
            window.Height = 900;
            var state = _state;
            window.ContentRendered += (_, _) => Screenshots.Run(window, vm, state, e.Args[shotIndex + 1], lsDir);
        }
        window.Show();
        var automated = _smoke || shotIndex >= 0;
        if (!automated) _ = vm.Updates.CheckOnStartupAsync();
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _state?.Host.Logger.Error("Unhandled UI exception", e.Exception);
        if (_smoke)
        {
            SmokeTest.Exceptions.Add(e.Exception.ToString());
            e.Handled = true;
            Shutdown(1);
            return;
        }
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
