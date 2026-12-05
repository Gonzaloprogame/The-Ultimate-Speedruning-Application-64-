using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Tusa64.App.ViewModels;
using Tusa64.Input.Model;
using Tusa64.LiveSplit;
using Tusa64.Services;

namespace Tusa64.App;

/// <summary>
/// "TUSA64.exe --screenshots &lt;dir&gt; [--livesplit &lt;dir&gt;]": creates a demo profile (SM64 16 Star, NTSC-U,
/// DualSense template) in the current data folder, visits every section and saves a PNG of each one.
/// Used by CI (portable mode) to produce the README screenshots from the real application.
/// </summary>
internal static class Screenshots
{
    private const double Width = 1440, Height = 900, Scale = 1.5;

    public static async void Run(Window window, MainViewModel vm, AppState state, string outDir, string? liveSplitDir)
    {
        int code = 0;
        try
        {
            Directory.CreateDirectory(outDir);
            // Fix the content size so the shots do not depend on the CI screen resolution (the window itself may be
            // clamped to a small screen; the element is laid out and rendered at this size regardless).
            var content = (FrameworkElement)window.Content;
            content.Width = Width;
            content.Height = Height;
            content.HorizontalAlignment = HorizontalAlignment.Left;
            content.VerticalAlignment = VerticalAlignment.Top;
            // Let the window grow to the content so it is not clipped by a smaller client area.
            window.SizeToContent = SizeToContent.WidthAndHeight;
            if (!string.IsNullOrEmpty(liveSplitDir))
                state.Host.SaveSettings(state.Host.Settings with { LiveSplitDirectory = liveSplitDir });

            var (profile, _) = state.Builder.Build("sm64", "16star", new ControllerChoice(ControllerFamily.DualSense, "DualSense"), "US");
            state.SetActive(state.SaveProfile(profile with { Name = "SM64 16 Star — DualSense" }));

            if (LiveSplitInstallation.IsRunning())
            {
                try { await state.Host.LiveSplit.StartIfStoppedAsync(); } catch (Exception ex) { state.Log.Warn("Demo timer: " + ex.Message); }
            }
            await vm.RefreshStatusAsync();

            T Page<T>() where T : PageViewModel => (T)vm.Nav.First(n => n.Page is T).Page;

            await Shot(window, vm, state, outDir, "01-panel", Page<DashboardViewModel>(), async () => await vm.Dashboard.VerifyCommand.ExecuteAsync(null));
            await Shot(window, vm, state, outDir, "02-configurar-categoria", vm.Wizard, () => { vm.Wizard.Step = 1; return Task.CompletedTask; });
            await Shot(window, vm, state, outDir, "03-configurar-mando", vm.Wizard, () => { vm.Wizard.Step = 2; return Task.CompletedTask; });
            await Shot(window, vm, state, outDir, "04-configurar-plan", vm.Wizard, () => vm.Wizard.BuildPlanCommand.ExecuteAsync(null));
            await Shot(window, vm, state, outDir, "05-juegos", Page<GamesViewModel>(), null);
            await Shot(window, vm, state, outDir, "06-project64", Page<Project64ViewModel>(), null);
            await Shot(window, vm, state, outDir, "07-livesplit", Page<LiveSplitViewModel>(), null);
            await Shot(window, vm, state, outDir, "07b-disenador-layouts", Page<LiveSplitViewModel>(), async () =>
            {
                var designer = Page<LiveSplitViewModel>().Designer;
                designer.CustomHex = "#C62828";
                await designer.GenerateCommand.ExecuteAsync(null);
                await Settle(window, 300);
                ScrollPageToEnd(window);
            });
            await Shot(window, vm, state, outDir, "07c-layout-pixel", Page<LiveSplitViewModel>(), async () =>
            {
                Page<LiveSplitViewModel>().Pixel.Refresh();
                await Settle(window, 300);
                ScrollTo<PixelLayoutViewModel>(window);
            });
            await Shot(window, vm, state, outDir, "08-controles", Page<ControlsViewModel>(), null);
            await Shot(window, vm, state, outDir, "09-autostop", Page<AutoStopViewModel>(), () => Page<AutoStopViewModel>().RunAllSimulationsCommand.ExecuteAsync(null));
            await Shot(window, vm, state, outDir, "10-perfiles", Page<ProfilesViewModel>(), null);

            if (LiveSplitInstallation.IsRunning())
            {
                try { await state.Host.LiveSplit.ResetAsync(); } catch { }
            }
        }
        catch (Exception ex)
        {
            state.Log.Error("Screenshots failed", ex);
            code = 1;
        }
        Application.Current.Shutdown(code);
    }

    private static async Task Shot(Window window, MainViewModel vm, AppState state, string dir, string name, PageViewModel page, Func<Task>? prepare)
    {
        vm.Navigate(page);
        await Settle(window, 500);
        if (prepare is not null) await prepare();
        await vm.RefreshStatusAsync();
        vm.ShowNotification = false;
        await Settle(window, 900);

        var root = (FrameworkElement)window.Content;
        root.UpdateLayout();
        var visual = new DrawingVisual();
        using (var ctx = visual.RenderOpen())
            ctx.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, Width, Height) }, null, new Rect(0, 0, Width * Scale, Height * Scale));
        var bmp = new RenderTargetBitmap((int)(Width * Scale), (int)(Height * Scale), 96, 96, PixelFormats.Pbgra32);
        bmp.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        var path = Path.Combine(dir, name + ".png");
        using (var fs = File.Create(path)) encoder.Save(fs);
        state.Log.Info($"Screenshot saved: {path}");
    }

    /// <summary>Scroll the page's main scroll viewer (the tallest one) to the bottom.</summary>
    /// <summary>Scrolls the page so the card bound to a <typeparamref name="T"/> starts at the top of the view.</summary>
    private static void ScrollTo<T>(DependencyObject root)
    {
        FrameworkElement? card = null;
        ScrollViewer? viewer = null;
        void Walk(DependencyObject d)
        {
            if (card is null && d is Border b && b.DataContext is T && b.Parent is not Border) card = b;
            if (d is ScrollViewer sv && sv.ScrollableHeight > 0 && (viewer is null || sv.ExtentHeight > viewer.ExtentHeight)) viewer = sv;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) Walk(VisualTreeHelper.GetChild(d, i));
        }
        Walk(root);
        if (card is null || viewer is null) return;
        var top = card.TransformToAncestor(viewer).Transform(new Point(0, 0)).Y;
        viewer.ScrollToVerticalOffset(viewer.VerticalOffset + top - 8);
    }

    private static void ScrollPageToEnd(DependencyObject root)
    {
        ScrollViewer? best = null;
        void Walk(DependencyObject d)
        {
            if (d is ScrollViewer sv && sv.ScrollableHeight > 0 && (best is null || sv.ExtentHeight > best.ExtentHeight)) best = sv;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) Walk(VisualTreeHelper.GetChild(d, i));
        }
        Walk(root);
        best?.ScrollToEnd();
    }

    private static async Task Settle(Window window, int ms)
    {
        await window.Dispatcher.InvokeAsync(() => window.UpdateLayout(), DispatcherPriority.ApplicationIdle);
        await Task.Delay(ms);
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }
}
