using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Tusa64.App.Infrastructure;
using Tusa64.LiveSplit;
using Tusa64.LiveSplit.Design;

namespace Tusa64.App.ViewModels;

public enum DesignSource { Automatic, Color, Image }

public sealed record ColorSwatch(string Name, Rgb Color)
{
    public SolidColorBrush Brush => LayoutPreview.Solid(Color);
    public string Hex => Color.ToCssHex();
}

public sealed record PreviewRow(string Name, string Delta, Brush DeltaBrush, string Time, Brush Background, double Height);

/// <summary>A WPF mock of how LiveSplit draws a generated layout (same colours, gradients, fonts and proportions).</summary>
public sealed class LayoutPreview
{
    public LayoutPreview(LayoutTheme theme, LayoutSpec spec)
    {
        Theme = theme;
        Width = theme.Width;
        Background = Gradient(theme.Background1, theme.Background2, theme.BackgroundType switch
        {
            LayoutBackground.SolidColor => ComponentGradient.Plain,
            LayoutBackground.HorizontalGradient => ComponentGradient.Horizontal,
            _ => ComponentGradient.Vertical,
        });
        Text = Solid(theme.Text);
        Title = Gradient(theme.Title1, theme.Title2, theme.TitleGradient);
        TitleText = $"{spec.GameName} - {spec.CategoryName}";
        Timer = Gradient(theme.Timer1, theme.Timer2, theme.TimerGradient);
        TimerText = Solid(theme.Ahead);
        TimerHeight = theme.TimerHeight;
        TextFont = new FontFamily(theme.TextFont);
        TimesFont = new FontFamily(theme.TimesFont);
        TimerFont = new FontFamily(theme.TimerFont);
        Separator = Solid(theme.Separators);

        // A run in progress, like the CI render: first split ahead, second behind, now on the third.
        var current = Gradient(theme.CurrentSplitTop, theme.CurrentSplitBottom, ComponentGradient.Vertical);
        double rowHeight = 25 + theme.SplitHeight;
        double total = 0;
        for (int i = 0; i < spec.Rows; i++)
        {
            total += 330.4 + 95.5 * i;
            var bg = i == 2 || (spec.Rows < 3 && i == spec.Rows - 1) ? current
                : theme.SplitsGradient switch
                {
                    ComponentGradient.Alternating => Solid(i % 2 == 0 ? theme.Splits1 : theme.Splits2),
                    _ => Gradient(theme.Splits1, theme.Splits2, theme.SplitsGradient),
                };
            var (delta, brush) = i switch
            {
                0 => ("−5.1", Solid(theme.Ahead)),
                1 => ("+5.4", Solid(theme.Behind)),
                _ => ("", Solid(theme.Text)),
            };
            var t = TimeSpan.FromSeconds(total);
            Rows.Add(new PreviewRow(i < spec.Segments.Count ? spec.Segments[i] : $"Split {i + 1}", delta, brush,
                t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss"), bg, rowHeight));
        }
        var info = Gradient(theme.Info1, theme.Info2, theme.InfoGradient);
        if (spec.ShowPreviousSegment) Info.Add(new PreviewRow("Previous Segment", "+10.5", Solid(theme.Behind), "", info, 31));
        if (spec.ShowSumOfBest) Info.Add(new PreviewRow("Sum of Best Segments", "", Text, "16:12", Gradient(theme.Info2, theme.Info1, theme.InfoGradient), 31));
        if (spec.ShowBestPossibleTime) Info.Add(new PreviewRow("Best Possible Time", "", Text, "16:12", info, 31));
    }

    public LayoutTheme Theme { get; }
    public double Width { get; }
    public Brush Background { get; }
    public Brush Text { get; }
    public Brush Title { get; }
    public string TitleText { get; }
    public Brush Timer { get; }
    public Brush TimerText { get; }
    public double TimerHeight { get; }
    public Brush Separator { get; }
    public FontFamily TextFont { get; }
    public FontFamily TimesFont { get; }
    public FontFamily TimerFont { get; }
    public ObservableCollection<PreviewRow> Rows { get; } = new();
    public ObservableCollection<PreviewRow> Info { get; } = new();
    public string Name => Theme.Name;
    public string Description => Theme.Description;
    public string ScoreText => $"Puntuación {Theme.Score:0}/100 · {Theme.TextFont} / {Theme.TimerFont}";
    public string Notes => string.Join(" · ", Theme.Notes);

    public static SolidColorBrush Solid(Rgb c)
    {
        var b = new SolidColorBrush(Color.FromArgb(c.A, c.R, c.G, c.B));
        b.Freeze();
        return b;
    }

    private static Brush Gradient(Rgb a, Rgb b, ComponentGradient g)
    {
        if (g == ComponentGradient.Plain) return Solid(a);
        var end = g == ComponentGradient.Horizontal ? new System.Windows.Point(1, 0) : new System.Windows.Point(0, 1);
        var brush = new LinearGradientBrush(Color.FromArgb(a.A, a.R, a.G, a.B), Color.FromArgb(b.A, b.R, b.G, b.B), new System.Windows.Point(0, 0), end);
        brush.Freeze();
        return brush;
    }
}

/// <summary>
/// "Diseñador de layouts": generates LiveSplit layouts locally (no internet, no AI service) from automatic palettes,
/// a chosen colour or the dominant colours of an image, previews them and saves the chosen one to TUSA64's layout
/// library (a new file; existing layouts are never overwritten).
/// </summary>
public sealed partial class LayoutDesignerViewModel : ObservableObject
{
    private readonly AppState _state;
    private readonly Action<string> _saved;
    private IReadOnlyCollection<string>? _fonts;

    public LayoutDesignerViewModel(AppState state, Action<string> saved)
    {
        _state = state;
        _saved = saved;
        foreach (var (name, color) in LayoutDesigner.Presets) Presets.Add(new ColorSwatch(name, color));
        selectedPreset = Presets.FirstOrDefault();
    }

    public ObservableCollection<ColorSwatch> Presets { get; } = new();
    public ObservableCollection<ColorSwatch> ImageColors { get; } = new();
    public ObservableCollection<LayoutPreview> Designs { get; } = new();
    public IReadOnlyList<int> QualityLevels { get; } = new[] { 1, 2, 3 };

    [ObservableProperty] private DesignSource source = DesignSource.Automatic;
    [ObservableProperty] private ColorSwatch? selectedPreset;
    [ObservableProperty] private string customHex = "";
    [ObservableProperty] private string imagePath = "";
    [ObservableProperty] private bool showPreviousSegment = true;
    [ObservableProperty] private bool showSumOfBest = true;
    [ObservableProperty] private bool showBestPossibleTime;
    [ObservableProperty] private int quality = 2;
    [ObservableProperty] private bool busy;
    [ObservableProperty] private string status = "Elige de dónde salen los colores y pulsa 'Generar diseños'. Todo se calcula en tu PC.";
    [ObservableProperty] private LayoutPreview? selectedDesign;

    public bool IsAutomatic { get => Source == DesignSource.Automatic; set { if (value) Source = DesignSource.Automatic; } }
    public bool IsColor { get => Source == DesignSource.Color; set { if (value) Source = DesignSource.Color; } }
    public bool IsImage { get => Source == DesignSource.Image; set { if (value) Source = DesignSource.Image; } }
    public bool HasDesigns => Designs.Count > 0;

    partial void OnSourceChanged(DesignSource value)
    {
        OnPropertyChanged(nameof(IsAutomatic));
        OnPropertyChanged(nameof(IsColor));
        OnPropertyChanged(nameof(IsImage));
    }

    [RelayCommand]
    private void SelectPreset(ColorSwatch? swatch)
    {
        CustomHex = "";
        SelectedPreset = swatch;
        Source = DesignSource.Color;
    }

    partial void OnSelectedPresetChanged(ColorSwatch? value)
    {
        if (value is not null) Source = DesignSource.Color;
    }

    partial void OnCustomHexChanged(string value)
    {
        if (!string.IsNullOrWhiteSpace(value)) Source = DesignSource.Color;
    }

    [RelayCommand]
    private async Task PickImageAsync()
    {
        var f = Dialogs.OpenFile("Imagen de la que sacar los colores (no se modifica)", "Imágenes|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.webp|Todos|*.*");
        if (f is null) return;
        await _state.RunSafeAsync("Leer imagen", async () =>
        {
            var pixels = await Task.Run(() => SamplePixels(f));
            var colors = await Task.Run(() => PaletteExtractor.Dominant(pixels, k: 6));
            ImageColors.Clear();
            int n = 1;
            foreach (var c in colors) ImageColors.Add(new ColorSwatch($"Color {n++}", c));
            ImagePath = f;
            Source = DesignSource.Image;
            Status = ImageColors.Count == 0 ? "No se encontraron colores en la imagen." : $"{ImageColors.Count} colores dominantes de {Path.GetFileName(f)}.";
        });
    }

    /// <summary>Decode and downscale to about 96 px; opaque pixels only.</summary>
    private static List<Rgb> SamplePixels(string path)
    {
        var decoder = BitmapDecoder.Create(new Uri(path), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
        BitmapSource frame = decoder.Frames[0];
        var scale = Math.Min(1.0, 96.0 / Math.Max(frame.PixelWidth, frame.PixelHeight));
        if (scale < 1) frame = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
        var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
        int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
        var buf = new byte[stride * h];
        bgra.CopyPixels(buf, stride, 0);
        var list = new List<Rgb>(w * h);
        for (int i = 0; i < buf.Length; i += 4)
            if (buf[i + 3] >= 128) list.Add(new Rgb(buf[i + 2], buf[i + 1], buf[i]));
        return list;
    }

    private IReadOnlyList<Rgb> Seeds()
    {
        switch (Source)
        {
            case DesignSource.Color:
                var hex = CustomHex.Trim().TrimStart('#');
                if (hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
                    return new[] { new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v) };
                return SelectedPreset is null ? Array.Empty<Rgb>() : new[] { SelectedPreset.Color };
            case DesignSource.Image:
                return ImageColors.Take(3).Select(c => c.Color).ToList();
            default:
                return Array.Empty<Rgb>();
        }
    }

    private LayoutSpec Spec()
    {
        var p = _state.ActiveProfile;
        var game = p is null ? null : _state.Host.Games.Find(p.GameId);
        var category = game?.Categories.FirstOrDefault(c => c.Id == p!.CategoryId);
        IReadOnlyList<string> segments = p?.LiveSplit.Segments.Count > 0 ? p.LiveSplit.Segments : category?.Splits ?? new List<string>();
        if (p is not null && File.Exists(p.LiveSplit.SplitsPath))
        {
            try { segments = SplitsFile.Read(p.LiveSplit.SplitsPath).Segments; } catch { }
        }
        if (segments.Count == 0) segments = new[] { "Bowser in the Dark World", "Bowser in the Fire Sea", "Bowser in the Sky" };
        return new LayoutSpec
        {
            GameName = game?.Name ?? "Super Mario 64",
            CategoryName = category?.Name ?? "16 Star",
            Segments = segments,
            ShowPreviousSegment = ShowPreviousSegment,
            ShowSumOfBest = ShowSumOfBest,
            ShowBestPossibleTime = ShowBestPossibleTime,
        };
    }

    /// <summary>GDI family names (what LiveSplit's System.Drawing fonts use), e.g. "Segoe UI Semibold".</summary>
    private static IReadOnlyCollection<string> InstalledFonts()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tf in Fonts.SystemTypefaces)
        {
            try
            {
                if (tf.TryGetGlyphTypeface(out var g))
                    foreach (var n in g.Win32FamilyNames.Values) names.Add(n);
            }
            catch { }
        }
        return names;
    }

    [RelayCommand]
    private async Task GenerateAsync()
    {
        if (Source == DesignSource.Image && ImageColors.Count == 0)
        {
            Status = "Elige primero una imagen.";
            return;
        }
        Busy = true;
        Status = "Generando y puntuando diseños…";
        await _state.RunSafeAsync("Generar layouts", async () =>
        {
            var spec = Spec();
            var seeds = Seeds();
            _fonts ??= await Task.Run(InstalledFonts);
            var request = new DesignRequest
            {
                Seeds = seeds,
                Count = 6,
                Candidates = Quality switch { 1 => 3000, 3 => 40000, _ => 12000 },
                RefineSteps = Quality switch { 1 => 200, 3 => 2500, _ => 800 },
                InstalledFonts = _fonts.Count > 0 ? _fonts : null,
            };
            var started = DateTime.UtcNow;
            var themes = await Task.Run(() => LayoutDesigner.Design(request));
            Designs.Clear();
            foreach (var t in themes) Designs.Add(new LayoutPreview(t, spec));
            SelectedDesign = Designs.FirstOrDefault();
            OnPropertyChanged(nameof(HasDesigns));
            Status = $"{Designs.Count} diseños para {spec.CategoryName} ({spec.Rows} splits, sin filas vacías) en {(DateTime.UtcNow - started).TotalSeconds:0.0} s. Elige uno y guárdalo.";
        });
        Busy = false;
    }

    [RelayCommand]
    private void SaveSelected() => Save(assign: false);

    [RelayCommand]
    private void SaveAndUse() => Save(assign: true);

    private void Save(bool assign)
    {
        if (SelectedDesign is null) return;
        var spec = Spec();
        _state.RunSafe("Guardar layout", () =>
        {
            var dir = _state.Host.Layouts.Directory_;
            Directory.CreateDirectory(dir);
            var baseName = $"TUSA64 {spec.CategoryName} - {SelectedDesign.Name}";
            foreach (var c in Path.GetInvalidFileNameChars()) baseName = baseName.Replace(c, '_');
            var path = Path.Combine(dir, baseName + ".lsl");
            for (int i = 2; File.Exists(path); i++) path = Path.Combine(dir, $"{baseName} ({i}).lsl"); // never overwrite
            LayoutWriter.Save(SelectedDesign.Theme, spec, path);
            if (assign && _state.ActiveProfile is { } p)
            {
                _state.SaveProfile(p with { LiveSplit = p.LiveSplit with { LayoutPath = path } });
                if (File.Exists(p.LiveSplit.SplitsPath)) SplitsFile.SetLayoutPath(p.LiveSplit.SplitsPath, path);
            }
            _saved(path);
            _state.Notify(assign && _state.ActiveProfile is not null
                ? $"Layout '{Path.GetFileNameWithoutExtension(path)}' guardado y asignado al perfil. Se verá la próxima vez que LiveSplit abra los splits."
                : $"Layout '{Path.GetFileNameWithoutExtension(path)}' guardado en la biblioteca.", NotifyLevel.Success);
        });
    }
}
