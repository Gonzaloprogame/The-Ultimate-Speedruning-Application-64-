using System.Globalization;
using System.Xml.Linq;

namespace Tusa64.LiveSplit.Design;

/// <summary>
/// Writes a complete LiveSplit layout (.lsl) from a <see cref="LayoutTheme"/>. Element names, order and value formats
/// follow the savers of LiveSplit 1.8.37 and of the component versions it ships (XMLLayoutSaver "1.6.1", Title 1.7.3,
/// Splits 1.6 with Columns 1.5, Timer 1.5, PreviousSegment 1.6, SumOfBest 1.4, RunPrediction 1.4): colours as ARGB hex,
/// floats in invariant culture, fonts as BinaryFormatter blobs (<see cref="LiveSplitFont"/>).
///
/// "No empty gaps": the Splits component shows exactly as many rows as the run has segments (ShowBlankSplits off),
/// and the window height is the sum of the component heights LiveSplit computes (Title ≈ 1.7 × line height, a split
/// row = 25 + SplitHeight plus a 1 px separator, the timer = TimerHeight, an info row = 31), so LiveSplit draws it at scale ≈ 1 with no
/// stretched empty area.
/// </summary>
public static class LayoutWriter
{
    /// <summary>
    /// Line height of a font relative to its pixel size, as GDI+ measures it (cell ascent + descent over the em):
    /// Segoe UI-like fonts ≈ 1.33; Press Start 2P 1.125 (the Title of LiveSplit 1.8.37 measured 30.6 px = 1.7 × 18 at
    /// 16 px in CI); VT323 has ascent + descent = 1 em (800 + 200, hhea).
    /// </summary>
    public static float LineFactor(string font) => font switch
    {
        "Press Start 2P" => 1.125f,
        "VT323" => 1.0f,
        _ => 1.33f,
    };

    public static float EstimatedHeight(LayoutTheme t, LayoutSpec s)
    {
        string titleFont = t.TitleFont ?? t.TextFont;
        float titleSize = t.TitleFont is null ? t.TextSize : t.TitleSize;
        float line = titleSize * LineFactor(titleFont) * 1.7f;
        // LiveSplit's Title is 1.7 × the measured line height whatever the line count; the extra factor for two lines is
        // what the Segoe UI layouts measured (≈ 1.46 em per line), so it is only applied to those fonts.
        float title = s.SingleLineTitle || LineFactor(titleFont) < 1.3f ? line : line * 1.45f;
        float splits = s.Rows * (26 + t.SplitHeight); // 25 + SplitHeight per row plus its 1 px separator (measured with LiveSplit 1.8.37)
        int info = (s.ShowPreviousSegment ? 1 : 0) + (s.ShowSumOfBest ? 1 : 0) + (s.ShowBestPossibleTime ? 1 : 0);
        return title + splits + t.TimerHeight + info * 31;
    }

    public static XDocument Build(LayoutTheme t, LayoutSpec s)
    {
        var components = new XElement("Components",
            Component("LiveSplit.Title.dll", TitleSettings(t, s)),
            Component("LiveSplit.Splits.dll", SplitsSettings(t, s)),
            Component("LiveSplit.Timer.dll", TimerSettings(t)));
        if (s.ShowPreviousSegment) components.Add(Component("LiveSplit.PreviousSegment.dll", PreviousSegmentSettings(t)));
        if (s.ShowSumOfBest) components.Add(Component("LiveSplit.SumOfBest.dll", SumOfBestSettings(t)));
        if (s.ShowBestPossibleTime) components.Add(Component("LiveSplit.RunPrediction.dll", RunPredictionSettings(t)));

        var root = new XElement("Layout", new XAttribute("version", "1.6.1"),
            new XElement("Mode", "Vertical"),
            new XElement("X", 100),
            new XElement("Y", 100),
            new XElement("VerticalWidth", t.Width),
            new XElement("VerticalHeight", (int)Math.Ceiling(EstimatedHeight(t, s))),
            new XElement("HorizontalWidth", -1),
            new XElement("HorizontalHeight", -1),
            LayoutSettings(t, s),
            components);
        return new XDocument(new XDeclaration("1.0", "UTF-8", null), root);
    }

    public static void Save(LayoutTheme t, LayoutSpec s, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        Build(t, s).Save(path);
    }

    private static XElement Component(string dll, XElement settings) => new("Component", new XElement("Path", dll), settings);

    private static XElement C(string name, Rgb c) => new(name, c.ToArgbHex());
    private static XElement B(string name, bool v) => new(name, v ? "True" : "False");
    private static XElement F(string name, float v) => new(name, v.ToString(CultureInfo.InvariantCulture));
    private static XElement Font(string name, LiveSplitFont f) => new(name, new XCData(f.ToBase64()));

    private static XElement LayoutSettings(LayoutTheme t, LayoutSpec s) => new("Settings",
        C("TextColor", t.Text),
        C("BackgroundColor", t.Background1),
        C("BackgroundColor2", t.Background2),
        C("ThinSeparatorsColor", t.ThinSeparators),
        C("SeparatorsColor", t.Separators),
        C("PersonalBestColor", t.PersonalBest),
        C("AheadGainingTimeColor", t.Ahead),
        C("AheadLosingTimeColor", t.AheadLosing),
        C("BehindGainingTimeColor", t.BehindGaining),
        C("BehindLosingTimeColor", t.Behind),
        C("BestSegmentColor", t.BestSegment),
        B("UseRainbowColor", false),
        C("NotRunningColor", t.NotRunning),
        C("PausedColor", t.Paused),
        C("TextOutlineColor", new Rgb(0, 0, 0, 0)),
        C("ShadowsColor", t.Shadows),
        Font("TimesFont", new LiveSplitFont(t.TimesFont, t.TimesSize, t.TimesStyle)),
        Font("TimerFont", new LiveSplitFont(t.TimerFont, t.TimerSize, t.TimerStyle)),
        Font("TextFont", new LiveSplitFont(t.TextFont, t.TextSize)),
        B("AlwaysOnTop", s.AlwaysOnTop),
        B("ShowBestSegments", true),
        B("AntiAliasing", true),
        B("DropShadows", t.DropShadows),
        new XElement("BackgroundType", t.BackgroundImagePng is null && t.BackgroundType == LayoutBackground.Image
            ? LayoutBackground.VerticalGradient.ToString() : t.BackgroundType.ToString()),
        t.BackgroundImagePng is null
            ? new XElement("BackgroundImage")
            : new XElement("BackgroundImage", new XCData(LiveSplitImage.ToBase64(t.BackgroundImagePng))),
        F("ImageOpacity", t.ImageOpacity),
        F("ImageBlur", 0f),
        F("Opacity", 1f),
        B("MousePassThroughWhileRunning", false));

    private static XElement TitleSettings(LayoutTheme t, LayoutSpec s) => new("Settings",
        new XElement("Version", "1.7.3"),
        B("ShowGameName", true),
        B("ShowCategoryName", true),
        B("ShowAttemptCount", true),
        B("ShowFinishedRunsCount", false),
        B("OverrideTitleFont", t.TitleFont is not null),
        B("OverrideTitleColor", t.TitleText is not null),
        Font("TitleFont", t.TitleFont is null ? new LiveSplitFont(t.TextFont, t.TextSize) : new LiveSplitFont(t.TitleFont, t.TitleSize)),
        B("SingleLine", s.SingleLineTitle),
        C("TitleColor", t.TitleText ?? t.Text),
        C("BackgroundColor", t.Title1),
        C("BackgroundColor2", t.Title2),
        new XElement("BackgroundGradient", Gradient(t.TitleGradient)),
        B("DisplayGameIcon", true),
        B("ShowRegion", false),
        B("ShowPlatform", false),
        B("ShowVariables", true),
        new XElement("TextAlignment", 2)); // Center

    private static XElement SplitsSettings(LayoutTheme t, LayoutSpec s) => new("Settings",
        new XElement("Version", "1.6"),
        C("CurrentSplitTopColor", t.CurrentSplitTop),
        C("CurrentSplitBottomColor", t.CurrentSplitBottom),
        new XElement("VisualSplitCount", s.Rows),
        new XElement("SplitPreviewCount", s.Rows > 4 ? 1 : 0),
        B("DisplayIcons", true),
        B("ShowThinSeparators", true),
        B("AlwaysShowLastSplit", true),
        F("SplitWidth", 20f),
        new XElement("SplitTimesAccuracy", "Seconds"),
        B("AutomaticAbbreviations", t.AutoAbbreviations),
        C("BeforeNamesColor", t.Text),
        C("CurrentNamesColor", t.Text),
        C("AfterNamesColor", t.Text),
        B("OverrideTextColor", false),
        C("BeforeTimesColor", t.Text),
        C("CurrentTimesColor", t.Text),
        C("AfterTimesColor", t.Text),
        B("OverrideTimesColor", false),
        B("ShowBlankSplits", false),
        B("LockLastSplit", true),
        F("IconSize", t.IconSize),
        B("IconShadows", t.IconShadows),
        F("SplitHeight", t.SplitHeight),
        new XElement("CurrentSplitGradient", "Vertical"),
        C("BackgroundColor", t.Splits1),
        C("BackgroundColor2", t.Splits2),
        new XElement("BackgroundGradient", t.SplitsGradient.ToString()),
        B("SeparatorLastSplit", true),
        new XElement("DeltasAccuracy", "Tenths"),
        B("DropDecimals", true),
        B("OverrideDeltasColor", false),
        C("DeltasColor", t.Text),
        B("Display2Rows", false),
        B("ShowColumnLabels", false),
        C("LabelsColor", t.Text),
        new XElement("Columns",
            Column("+/-", "Delta"),
            Column("Time", "SplitTime")));

    private static XElement Column(string name, string type) => new("Settings",
        new XElement("Version", "1.5"),
        new XElement("Name", name),
        new XElement("Type", type),
        new XElement("Comparison", "Current Comparison"),
        new XElement("TimingMethod", "Current Timing Method"));

    private static XElement TimerSettings(LayoutTheme t) => new("Settings",
        new XElement("Version", "1.5"),
        F("TimerHeight", t.TimerHeight),
        F("TimerWidth", 225f),
        new XElement("TimerFormat", "1.23"),
        B("OverrideSplitColors", false),
        B("ShowGradient", true),
        C("TimerColor", t.TimerColor),
        C("BackgroundColor", t.Timer1),
        C("BackgroundColor2", t.Timer2),
        new XElement("BackgroundGradient", Gradient(t.TimerGradient)),
        B("CenterTimer", false),
        new XElement("TimingMethod", "Current Timing Method"),
        F("DecimalsSize", 35f));

    private static XElement PreviousSegmentSettings(LayoutTheme t) => new("Settings",
        new XElement("Version", "1.6"),
        C("TextColor", t.Text),
        B("OverrideTextColor", false),
        C("BackgroundColor", t.Info1),
        C("BackgroundColor2", t.Info2),
        new XElement("BackgroundGradient", Gradient(t.InfoGradient)),
        new XElement("DeltaAccuracy", "Tenths"),
        B("DropDecimals", true),
        new XElement("Comparison", "Current Comparison"),
        B("Display2Rows", false),
        B("ShowPossibleTimeSave", false),
        new XElement("TimeSaveAccuracy", "Tenths"));

    private static XElement SumOfBestSettings(LayoutTheme t) => new("Settings",
        new XElement("Version", "1.4"),
        C("TextColor", t.Text),
        B("OverrideTextColor", false),
        C("TimeColor", t.Text),
        B("OverrideTimeColor", false),
        new XElement("Accuracy", "Seconds"),
        C("BackgroundColor", t.Info2),
        C("BackgroundColor2", t.Info1),
        new XElement("BackgroundGradient", Gradient(t.InfoGradient)),
        B("Display2Rows", false));

    private static XElement RunPredictionSettings(LayoutTheme t) => new("Settings",
        new XElement("Version", "1.4"),
        C("TextColor", t.Text),
        B("OverrideTextColor", false),
        C("TimeColor", t.Text),
        B("OverrideTimeColor", false),
        new XElement("Accuracy", "Seconds"),
        C("BackgroundColor", t.Info1),
        C("BackgroundColor2", t.Info2),
        new XElement("BackgroundGradient", Gradient(t.InfoGradient)),
        new XElement("Comparison", "Best Segments"),
        B("Display2Rows", false));

    /// <summary>Title/Timer/info components only know Plain/Vertical/Horizontal.</summary>
    private static string Gradient(ComponentGradient g) => g == ComponentGradient.Alternating ? "Vertical" : g.ToString();
}
