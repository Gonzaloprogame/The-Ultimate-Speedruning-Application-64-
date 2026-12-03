using System.Windows;
using System.Windows.Interop;
using Tusa64.App.ViewModels;
using Tusa64.Input.Windows;

namespace Tusa64.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        try
        {
            // DirectInput needs a top-level window handle; background + non-exclusive so Project64 keeps working.
            vm.State.Devices = new DirectInputDeviceProvider(new WindowInteropHelper(this).Handle);
        }
        catch (Exception ex)
        {
            vm.State.Notify("DirectInput no disponible: " + ex.Message, NotifyLevel.Warning);
        }
        _ = vm.RefreshStatusAsync();
    }
}
