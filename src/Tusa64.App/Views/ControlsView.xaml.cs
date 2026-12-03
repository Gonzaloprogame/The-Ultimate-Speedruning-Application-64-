using System.Windows.Controls;
using System.Windows.Input;
using Tusa64.App.Infrastructure;
using Tusa64.App.ViewModels;

namespace Tusa64.App.Views;

public partial class ControlsView : UserControl
{
    public ControlsView()
    {
        InitializeComponent();
        Loaded += (_, _) => Focus();
    }

    private ControlsViewModel? Vm => DataContext as ControlsViewModel;

    private static Key RealKey(KeyEventArgs e) => e.Key == Key.System ? e.SystemKey : e.Key;

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Vm is null || e.IsRepeat) return;
        if (e.OriginalSource is TextBox) return; // typing the profile name
        var key = RealKey(e);
        if (KeyboardScanCodes.ToDik(key) is int dik && Vm.OnKeyDown(dik, key == Key.Escape)) e.Handled = true;
    }

    private void OnPreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (Vm is null) return;
        if (KeyboardScanCodes.ToDik(RealKey(e)) is int dik) Vm.OnKeyUp(dik);
    }
}
