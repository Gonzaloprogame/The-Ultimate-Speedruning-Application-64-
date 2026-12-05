namespace Tusa64.LiveSplit.Design;

/// <summary>LiveSplit's layout-level background (BackgroundType enum of LiveSplit 1.8.37).</summary>
public enum LayoutBackground { SolidColor, VerticalGradient, HorizontalGradient, Image }

/// <summary>Component background gradients ("Plain", "Vertical", "Horizontal"; Splits also has "Alternating").</summary>
public enum ComponentGradient { Plain, Vertical, Horizontal, Alternating }

/// <summary>Every colour and font of a generated layout. Produced by <see cref="LayoutDesigner"/>, written by <see cref="LayoutWriter"/>.</summary>
public sealed record LayoutTheme
{
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";

    // Layout (window) background and global colours.
    public Rgb Background1 { get; init; }
    public Rgb Background2 { get; init; }
    public LayoutBackground BackgroundType { get; init; } = LayoutBackground.VerticalGradient;
    public Rgb Text { get; init; } = new(255, 255, 255);
    public Rgb Separators { get; init; } = new(255, 255, 255, 36);
    public Rgb ThinSeparators { get; init; } = new(255, 255, 255, 3);
    public Rgb Ahead { get; init; }
    public Rgb AheadLosing { get; init; }
    public Rgb Behind { get; init; }
    public Rgb BehindGaining { get; init; }
    public Rgb BestSegment { get; init; }
    public Rgb PersonalBest { get; init; }
    public Rgb NotRunning { get; init; }
    public Rgb Paused { get; init; } = new(122, 122, 122);
    public Rgb Shadows { get; init; } = new(0, 0, 0, 128);

    // Title.
    public Rgb Title1 { get; init; }
    public Rgb Title2 { get; init; }
    public ComponentGradient TitleGradient { get; init; } = ComponentGradient.Vertical;

    // Splits.
    public Rgb Splits1 { get; init; }
    public Rgb Splits2 { get; init; }
    public ComponentGradient SplitsGradient { get; init; } = ComponentGradient.Alternating;
    public Rgb CurrentSplitTop { get; init; }
    public Rgb CurrentSplitBottom { get; init; }

    // Timer and the small info rows below it.
    public Rgb Timer1 { get; init; }
    public Rgb Timer2 { get; init; }
    public ComponentGradient TimerGradient { get; init; } = ComponentGradient.Plain;
    public Rgb Info1 { get; init; }
    public Rgb Info2 { get; init; }
    public ComponentGradient InfoGradient { get; init; } = ComponentGradient.Vertical;

    // Fonts (family names; the default sizes are LiveSplit's own: 16 px text and times, 43.75 px timer).
    public string TextFont { get; init; } = "Segoe UI";
    public string TimesFont { get; init; } = "Segoe UI";
    public string TimerFont { get; init; } = "Century Gothic";
    public float TextSize { get; init; } = 16f;
    public float TimesSize { get; init; } = 16f;
    public float TimerSize { get; init; } = 43.75f;
    public FontWeightStyle TimesStyle { get; init; } = FontWeightStyle.Bold;
    public FontWeightStyle TimerStyle { get; init; } = FontWeightStyle.Bold;

    /// <summary>Own font for the Title component (OverrideTitleFont); null = the text font.</summary>
    public string? TitleFont { get; init; }
    public float TitleSize { get; init; } = 16f;
    /// <summary>Own colour for the game and category names (OverrideTitleColor); null = the text colour.</summary>
    public Rgb? TitleText { get; init; }

    /// <summary>Layout background picture (PNG) for <see cref="LayoutBackground.Image"/>; LiveSplit stretches it to the window.</summary>
    public byte[]? BackgroundImagePng { get; init; }
    public float ImageOpacity { get; init; } = 1f;

    // Split icons and text effects.
    public float IconSize { get; init; } = 24f;
    public bool IconShadows { get; init; } = true;
    public bool DropShadows { get; init; } = true;
    /// <summary>LiveSplit's own split-name abbreviations ("Bowser in the Dark World" → shorter forms) when a name does not fit.</summary>
    public bool AutoAbbreviations { get; init; }
    public Rgb TimerColor { get; init; } = new(170, 170, 170);

    // Proportions.
    public float SplitHeight { get; init; } = 3.6f;
    public float TimerHeight { get; init; } = 69;
    public int Width { get; init; } = 286;

    /// <summary>Score of the designer (0..100) and the reasons, for the UI.</summary>
    public double Score { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();
}

/// <summary>What the layout has to show.</summary>
public sealed record LayoutSpec
{
    public string GameName { get; init; } = "";
    public string CategoryName { get; init; } = "";
    /// <summary>Segment names of the run: the splits component shows exactly this many rows (no blank rows).</summary>
    public IReadOnlyList<string> Segments { get; init; } = Array.Empty<string>();
    /// <summary>Maximum split rows; longer runs scroll (LiveSplit keeps the last split pinned).</summary>
    public int MaxRows { get; init; } = 16;
    public bool ShowPreviousSegment { get; init; } = true;
    public bool ShowSumOfBest { get; init; } = true;
    public bool ShowBestPossibleTime { get; init; } = false;
    public bool SingleLineTitle { get; init; } = true;
    public bool AlwaysOnTop { get; init; } = true;

    public int Rows => Math.Clamp(Segments.Count, 1, Math.Max(1, MaxRows));
}
