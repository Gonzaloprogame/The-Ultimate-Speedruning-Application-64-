namespace Tusa64.LiveSplit.Design;

/// <summary>
/// The "Pixel" layout: pixel fonts (Press Start 2P for the title, VT323 for splits and timer — both SIL Open Font
/// License, shipped in Data/fonts), a night-sky pixel background drawn to the window size, translucent panels so the
/// sky shows through, and 32 × 32 pixel icons for the splits (<see cref="PixelArt"/>). All artwork is original.
/// </summary>
public static class PixelLayout
{
    public const string Name = "Pixel";
    public const string TitleFontName = "Press Start 2P";
    public const string TextFontName = "VT323";

    /// <summary>Font families the layout uses and the files in Data/fonts that provide them.</summary>
    public static readonly IReadOnlyList<(string Family, string File)> Fonts = new[]
    {
        (TitleFontName, "PressStart2P-Regular.ttf"),
        (TextFontName, "VT323-Regular.ttf"),
    };

    public enum FontState { Missing, CurrentUserOnly, AllUsers }

    /// <summary>
    /// Whether each pixel font is installed: in the Windows Fonts folder or listed by the system (all users), or only
    /// in the per-user fonts folder (%LOCALAPPDATA%\Microsoft\Windows\Fonts, where the font viewer's "Install" puts it).
    /// </summary>
    public static IReadOnlyList<(string Family, string File, FontState State)> CheckFonts(
        string machineFontsDir, string userFontsDir, IReadOnlyCollection<string> systemFamilies) =>
        Fonts.Select(f =>
        {
            var state = File.Exists(Path.Combine(machineFontsDir, f.File)) || systemFamilies.Contains(f.Family, StringComparer.OrdinalIgnoreCase)
                ? FontState.AllUsers
                : File.Exists(Path.Combine(userFontsDir, f.File)) ? FontState.CurrentUserOnly : FontState.Missing;
            return (f.Family, f.File, state);
        }).ToList();

    private static readonly Rgb Clear = new(0, 0, 0, 0);
    private static Rgb Shade(byte alpha) => new(8, 4, 20, alpha);

    /// <summary>
    /// The pixel layout always uses a one-line title: two 16 px lines do not fit in the height LiveSplit gives the
    /// Title (1.7 lines), and on one line LiveSplit shortens it itself ("SM64 - 120 Star") when it does not fit.
    /// </summary>
    public static LayoutSpec Adjust(LayoutSpec spec) => spec with { SingleLineTitle = true };

    /// <summary>The theme for <paramref name="spec"/> (pass it through <see cref="Adjust"/> and write the layout with that spec).</summary>
    public static LayoutTheme Theme(LayoutSpec spec, bool withBackground = true)
    {
        spec = Adjust(spec);
        var theme = new LayoutTheme
        {
            Name = Name,
            Description = "Fuentes pixel, cielo nocturno pixelado e iconos pixel en cada split.",
            Background1 = new Rgb(12, 8, 30),
            Background2 = new Rgb(70, 32, 104),
            BackgroundType = LayoutBackground.VerticalGradient,
            Text = new Rgb(244, 240, 255),
            Separators = new Rgb(140, 90, 210, 150),
            ThinSeparators = new Rgb(255, 255, 255, 14),
            Ahead = new Rgb(62, 224, 122),
            AheadLosing = new Rgb(150, 232, 176),
            Behind = new Rgb(255, 77, 109),
            BehindGaining = new Rgb(255, 154, 174),
            BestSegment = new Rgb(255, 210, 63),
            PersonalBest = new Rgb(77, 210, 255),
            NotRunning = new Rgb(214, 204, 244),
            Paused = new Rgb(138, 128, 168),
            Shadows = new Rgb(0, 0, 0, 170),

            Title1 = Shade(150),
            Title2 = Shade(70),
            TitleGradient = ComponentGradient.Vertical,
            TitleFont = TitleFontName,
            TitleSize = 16f, // Press Start 2P is drawn on an 8-unit grid: 16 px = 2 screen pixels per font pixel
            TitleText = new Rgb(255, 210, 63),

            Splits1 = Clear,
            Splits2 = Shade(60),
            SplitsGradient = ComponentGradient.Alternating,
            CurrentSplitTop = new Rgb(176, 79, 208, 190),
            CurrentSplitBottom = new Rgb(90, 40, 144, 190),

            Timer1 = Shade(40),
            Timer2 = Shade(130),
            TimerGradient = ComponentGradient.Vertical,
            Info1 = Shade(120),
            Info2 = Shade(150),
            InfoGradient = ComponentGradient.Vertical,

            TextFont = TextFontName,
            TimesFont = TextFontName,
            TimerFont = TextFontName,
            TextSize = 22f,
            TimesSize = 22f,
            TimerSize = 50f,
            TimesStyle = FontWeightStyle.Regular,
            TimerStyle = FontWeightStyle.Regular,
            TimerColor = new Rgb(214, 204, 244),

            IconSize = 32f,
            IconShadows = false,
            DropShadows = true,
            AutoAbbreviations = true,
            SplitHeight = 9f, // 25 + 9 = 34 px rows: room for the 32 px icons
            TimerHeight = 72f,
            Width = 320,
        };
        if (!withBackground) return theme;

        int height = (int)Math.Ceiling(LayoutWriter.EstimatedHeight(theme, spec));
        return theme with
        {
            BackgroundType = LayoutBackground.Image,
            BackgroundImagePng = PixelArt.NightSkyPng(theme.Width, height),
            ImageOpacity = 1f,
        };
    }

    private static readonly Lazy<HashSet<string>> OwnIcons = new(() =>
        Enum.GetValues<PixelIcon>().Select(i => LiveSplitImage.ToBase64(PixelArt.IconPng(i))).ToHashSet(StringComparer.Ordinal));

    /// <summary>True if an icon element holds one of the pixel icons (so TUSA64 may replace it freely).</summary>
    public static bool IsPixelIcon(string base64) => OwnIcons.Value.Contains(base64.Trim());

    /// <summary>
    /// Adds the pixel icons to a splits file: a game icon and one icon per split, chosen by the split's name.
    /// Icons the runner put there themselves are kept unless <paramref name="replaceOtherIcons"/>.
    /// </summary>
    public static SplitsFile.IconChanges ApplyIcons(System.Xml.Linq.XDocument doc, bool replaceOtherIcons) =>
        SplitsFile.SetIcons(doc,
            name => PixelArt.IconPng(PixelArt.IconFor(name)),
            PixelArt.IconPng(PixelIcon.Game),
            current => replaceOtherIcons || IsPixelIcon(current));
}
