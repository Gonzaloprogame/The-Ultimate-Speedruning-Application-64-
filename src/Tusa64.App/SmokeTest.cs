using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Tusa64.App.ViewModels;

namespace Tusa64.App;

/// <summary>
/// "TUSA64.exe --smoke-test": opens the main window, visits every section (instantiating every view and
/// its bindings), and exits with 0 only if no exception and no data-binding error occurred. Used by CI on Windows.
/// It never opens dialogs, never launches tools and never writes outside the data folder.
/// </summary>
internal static class SmokeTest
{
    private sealed class BindingErrorListener : TraceListener
    {
        public readonly List<string> Errors = new();
        public override void Write(string? message) { }
        public override void WriteLine(string? message) { if (message is not null) lock (Errors) Errors.Add(message); }
    }

    private static BindingErrorListener? _listener;
    public static List<string> Exceptions { get; } = new();

    public static void Install()
    {
        _listener = new BindingErrorListener();
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(_listener);
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
    }

    public static async void Run(Window window, MainViewModel vm, AppState state)
    {
        int code = 0;
        try
        {
            foreach (var item in vm.Nav)
            {
                vm.SelectedNav = item;
                await window.Dispatcher.InvokeAsync(() => window.UpdateLayout(), DispatcherPriority.Background);
                await Task.Delay(400);
                state.Log.Info($"Smoke test: visited '{item.Title}'");
            }
            vm.SelectedNav = vm.Nav[0];
            await Task.Delay(300);
        }
        catch (Exception ex)
        {
            Exceptions.Add(ex.ToString());
        }
        var bindingErrors = _listener?.Errors.ToList() ?? new List<string>();
        foreach (var e in bindingErrors) state.Log.Error("Binding error: " + e);
        foreach (var e in Exceptions) state.Log.Error("Exception: " + e);
        if (bindingErrors.Count > 0 || Exceptions.Count > 0) code = 1;
        state.Log.Info($"Smoke test finished: {(code == 0 ? "OK" : "FAILED")} ({bindingErrors.Count} binding errors, {Exceptions.Count} exceptions)");
        Application.Current.Shutdown(code);
    }
}
