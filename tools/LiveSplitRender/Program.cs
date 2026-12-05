using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using LiveSplit.Model;
using LiveSplit.Model.Comparisons;
using LiveSplit.Options.SettingsFactories;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using LiveSplit.UI.LayoutFactories;

// Usage: LiveSplitRender.exe <folder with .lsl files> <output folder>
// For each layout: loads it with LiveSplit's own XMLLayoutFactory (exactly what "Open Layout" does), simulates a run in
// progress (two splits done against a PB) and paints it the way TimerForm.PaintForm does. Fails if any layout does not load.
internal static class Program
{
    private sealed class Invalidator : IInvalidator
    {
        public Matrix Transform { get; set; } = new Matrix();
        public void Invalidate(float x, float y, float width, float height) { }
    }

    private static int Main(string[] args)
    {
        ComponentManager.BasePath = AppDomain.CurrentDomain.BaseDirectory;
        // TimerForm loads these at startup; StandardSettingsFactory reads them.
        ComponentManager.RaceProviderFactories = ComponentManager.LoadAllFactories<IRaceProviderFactory>();
        Directory.CreateDirectory(args[1]);
        int failures = 0;
        foreach (var file in Directory.GetFiles(args[0], "*.lsl").OrderBy(f => f))
        {
            try
            {
                Render(file, Path.Combine(args[1], Path.GetFileNameWithoutExtension(file) + ".png"));
                Console.WriteLine("OK   " + Path.GetFileName(file));
            }
            catch (Exception ex)
            {
                failures++;
                Console.WriteLine("FAIL " + Path.GetFileName(file) + ": " + ex);
            }
        }
        return failures == 0 ? 0 : 1;
    }

    private static void Render(string layoutPath, string pngPath)
    {
        var run = new Run(new StandardComparisonGeneratorsFactory()) { GameName = "Super Mario 64", CategoryName = "16 Star" };
        var pb = new[] { 330.4, 755.9, 1001.2 };
        var best = new[] { 322.0, 410.5, 240.1 };
        var names = new[] { "Bowser in the Dark World", "Bowser in the Fire Sea", "Bowser in the Sky" };
        for (int i = 0; i < names.Length; i++)
            run.AddSegment(names[i], new Time(TimingMethod.RealTime, TimeSpan.FromSeconds(pb[i])), new Time(TimingMethod.RealTime, TimeSpan.FromSeconds(best[i])));
        run.FixSplits();

        var settings = new StandardSettingsFactory().Create();
        var form = new System.Windows.Forms.Form();
        var state = new LiveSplitState(run, form, null, null, settings);
        ILayout layout;
        using (var stream = File.OpenRead(layoutPath))
            layout = new XMLLayoutFactory(stream).Create(state);
        state.Layout = layout;
        state.LayoutSettings = layout.Settings;
        state.CurrentComparison = Run.PersonalBestComparisonName;
        state.CurrentTimingMethod = TimingMethod.RealTime;

        // A run in progress: split 1 ahead, split 2 behind, now on the last segment.
        var model = new TimerModel { CurrentState = state };
        model.Start();
        state.AdjustedStartTime = state.StartTimeWithOffset = TimeStamp.Now - TimeSpan.FromSeconds(325.2);
        model.Split();
        state.AdjustedStartTime = state.StartTimeWithOffset = TimeStamp.Now - TimeSpan.FromSeconds(761.3);
        model.Split();
        state.AdjustedStartTime = state.StartTimeWithOffset = TimeStamp.Now - TimeSpan.FromSeconds(842.6);

        var renderer = new ComponentRenderer { VisibleComponents = layout.Components };
        int width = layout.VerticalWidth, height = layout.VerticalHeight;
        using var bmp = new Bitmap(width * 2, height * 2);
        for (int pass = 0; pass < 2; pass++) // component heights are measured while drawing: paint twice, like the live window
        {
            using var g = Graphics.FromImage(bmp);
            g.ScaleTransform(2, 2);
            var s = layout.Settings;
            using (var brush = new LinearGradientBrush(new PointF(0, 0),
                       s.BackgroundType == LiveSplit.Options.BackgroundType.HorizontalGradient ? new PointF(width, 0) : new PointF(0, height),
                       s.BackgroundColor, s.BackgroundType == LiveSplit.Options.BackgroundType.SolidColor ? s.BackgroundColor : s.BackgroundColor2))
                g.FillRectangle(brush, 0, 0, width, height);
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            g.CompositingQuality = CompositingQuality.GammaCorrected;
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            renderer.CalculateOverallSize(LayoutMode.Vertical);
            float scale = height / renderer.OverallSize;
            renderer.Update(new Invalidator(), state, width / scale, height / scale, LayoutMode.Vertical);
            g.ScaleTransform(scale, scale);
            renderer.Render(g, state, width / scale, height / scale, LayoutMode.Vertical, new Region(new Rectangle(0, 0, width * 4, height * 4)));
        }
        bmp.Save(pngPath, ImageFormat.Png);
        Console.WriteLine($"     {width}x{height}, content height {renderer.OverallSize:0.#} (scale {height / renderer.OverallSize:0.00})");
    }
}
