namespace Tusa64.LiveSplit.Design;

public enum ColorHarmony { Analogous, Complementary, SplitComplementary, Triadic, Monochrome }

/// <summary>What the person asks the designer for.</summary>
public sealed record DesignRequest
{
    /// <summary>Colours to build around (picked by hand, or the dominant colours of an image). Empty = free choice.</summary>
    public IReadOnlyList<Rgb> Seeds { get; init; } = Array.Empty<Rgb>();
    /// <summary>How many finished designs to return.</summary>
    public int Count { get; init; } = 6;
    /// <summary>Candidates explored. More = slower and better; the default takes well under a second.</summary>
    public int Candidates { get; init; } = 6000;
    /// <summary>Hill-climbing rounds applied to the best candidates.</summary>
    public int RefineSteps { get; init; } = 400;
    public int RandomSeed { get; init; } = Environment.TickCount;
    /// <summary>Font families that exist on this PC (null = assume the Windows 10/11 defaults).</summary>
    public IReadOnlyCollection<string>? InstalledFonts { get; init; }
}

/// <summary>
/// Local, deterministic layout designer: samples thousands of colour schemes built from colour-harmony rules
/// (analogous, complementary, split-complementary, triadic, monochrome) around the requested colours, scores each one
/// and refines the best by hill climbing. Score terms:
/// • legibility: WCAG contrast of the text on every background (title, splits, current split, timer, info rows) and of
///   the ahead/behind/best/PB colours on the split rows — anything under 4.5:1 (text) or 3:1 (deltas) is penalised hard;
/// • colour: backgrounds must actually be coloured (chroma), but not glaring;
/// • hierarchy: the current split must stand out from the rows; gradients visible but subtle;
/// • meaning: the current-split highlight must not look like the "behind" red or "ahead" green;
/// • fidelity: close to the requested colours.
/// Delta colours keep LiveSplit's meaning (green ahead, red behind, gold best segment, blue PB); only their lightness is
/// tuned to the background.
/// </summary>
public static class LayoutDesigner
{
    /// <summary>Families present on a standard Windows 10/11 install, as text/times/timer combinations.</summary>
    private static readonly (string Text, string Times, string Timer)[] FontSets =
    {
        ("Segoe UI", "Segoe UI", "Segoe UI Semibold"),
        ("Segoe UI", "Segoe UI Semibold", "Segoe UI Black"),
        ("Segoe UI", "Consolas", "Consolas"),
        ("Trebuchet MS", "Trebuchet MS", "Trebuchet MS"),
        ("Verdana", "Verdana", "Verdana"),
        ("Bahnschrift", "Bahnschrift", "Bahnschrift"),
        ("Segoe UI", "Bahnschrift", "Bahnschrift"),
        ("Franklin Gothic Medium", "Franklin Gothic Medium", "Franklin Gothic Medium"),
        ("Arial", "Arial", "Arial Black"),
    };

    /// <summary>Named starting points when the person gives no colours (castle, lava, ice, night, forest, royal…).</summary>
    public static IReadOnlyList<(string Name, Rgb Color)> Presets { get; } = new[]
    {
        ("Castillo", new Rgb(0xC6, 0x28, 0x28)),
        ("Cielo", new Rgb(0x1E, 0x88, 0xE5)),
        ("Estrella", new Rgb(0xF9, 0xA8, 0x25)),
        ("Lava", new Rgb(0xE6, 0x51, 0x00)),
        ("Hielo", new Rgb(0x4D, 0xD0, 0xE1)),
        ("Noche", new Rgb(0x30, 0x3F, 0x9F)),
        ("Bosque", new Rgb(0x2E, 0x7D, 0x32)),
        ("Real", new Rgb(0x8E, 0x24, 0xAA)),
    };

    private const double AheadHue = 140, BehindHue = 4, BestHue = 45, PbHue = 205;

    private sealed record Genome(
        double Hue, double Hue2, ColorHarmony Harmony, double BgSat, double BgLight, double BgSpread,
        double AccentSat, double AccentLight, double TextTint, LayoutBackground BgType,
        ComponentGradient TitleGradient, int FontSet, float SplitHeight, float TimerHeight, int Width, double SeedIndex);

    public static IReadOnlyList<LayoutTheme> Design(DesignRequest request)
    {
        var rng = new Random(request.RandomSeed);
        var seeds = request.Seeds.Count > 0 ? request.Seeds : Presets.Select(p => p.Color).ToList();
        var fonts = UsableFontSets(request.InstalledFonts);

        var pool = new List<(Genome G, LayoutTheme T)>(request.Candidates);
        for (int i = 0; i < Math.Max(request.Candidates, request.Count); i++)
        {
            var g = RandomGenome(rng, seeds, fonts);
            pool.Add((g, Evaluate(g, seeds, fonts)));
        }

        // Refine the best few by small mutations (hill climbing): keeps any change that raises the score.
        var best = pool.OrderByDescending(p => p.T.Score).Take(Math.Max(request.Count * 4, 12)).ToList();
        for (int k = 0; k < best.Count; k++)
        {
            var (g, t) = best[k];
            for (int step = 0; step < request.RefineSteps; step++)
            {
                var m = Mutate(g, rng, fonts);
                var mt = Evaluate(m, seeds, fonts);
                if (mt.Score > t.Score) (g, t) = (m, mt);
            }
            best[k] = (g, t);
        }

        // Diverse top-N: skip designs too similar (hue, harmony and look) to one already chosen.
        var chosen = new List<(Genome G, LayoutTheme T)>();
        foreach (var c in best.OrderByDescending(b => b.T.Score))
        {
            if (chosen.Any(x => Rgb.HueDistance(x.G.Hue, c.G.Hue) < 18 && x.G.Harmony == c.G.Harmony)) continue;
            chosen.Add(c);
            if (chosen.Count == request.Count) break;
        }
        foreach (var c in best.OrderByDescending(b => b.T.Score))
        {
            if (chosen.Count >= request.Count) break;
            if (!chosen.Contains(c)) chosen.Add(c);
        }
        return chosen.Select((c, i) => c.T with { Name = $"{NameFor(c.G)} {i + 1}" }).ToList();
    }

    private static IReadOnlyList<(string Text, string Times, string Timer)> UsableFontSets(IReadOnlyCollection<string>? installed)
    {
        if (installed is null || installed.Count == 0) return FontSets;
        var set = new HashSet<string>(installed, StringComparer.OrdinalIgnoreCase);
        var ok = FontSets.Where(f => set.Contains(f.Text) && set.Contains(f.Times) && set.Contains(f.Timer)).ToList();
        return ok.Count > 0 ? ok : new[] { FontSets[0] };
    }

    private static Genome RandomGenome(Random r, IReadOnlyList<Rgb> seeds, IReadOnlyList<(string, string, string)> fonts)
    {
        int si = r.Next(seeds.Count);
        var (h, s, _) = seeds[si].ToHsl();
        var harmony = (ColorHarmony)r.Next(5);
        double hue2 = harmony switch
        {
            ColorHarmony.Analogous => h + (r.Next(2) == 0 ? -1 : 1) * (20 + r.NextDouble() * 25),
            ColorHarmony.Complementary => h + 180,
            ColorHarmony.SplitComplementary => h + (r.Next(2) == 0 ? 150 : 210),
            ColorHarmony.Triadic => h + (r.Next(2) == 0 ? 120 : 240),
            _ => h,
        };
        // Two seeds (e.g. picked from an image) can define the pair directly.
        if (seeds.Count > 1 && r.NextDouble() < 0.35) hue2 = seeds[(si + 1 + r.Next(seeds.Count - 1)) % seeds.Count].ToHsl().H;
        return new Genome(
            Hue: h + (r.NextDouble() - 0.5) * 10,
            Hue2: hue2,
            Harmony: harmony,
            BgSat: Math.Clamp(0.25 + r.NextDouble() * 0.5 * Math.Max(0.4, s), 0.15, 0.8),
            BgLight: 0.07 + r.NextDouble() * 0.16,
            BgSpread: 0.03 + r.NextDouble() * 0.12,
            AccentSat: 0.5 + r.NextDouble() * 0.45,
            AccentLight: 0.3 + r.NextDouble() * 0.25,
            TextTint: r.NextDouble() * 0.35,
            BgType: (LayoutBackground)r.Next(3),
            TitleGradient: r.Next(3) == 0 ? ComponentGradient.Horizontal : ComponentGradient.Vertical,
            FontSet: r.Next(fonts.Count),
            SplitHeight: (float)Math.Round(2 + r.NextDouble() * 6, 1),
            TimerHeight: 56 + r.Next(20),
            Width: 270 + 10 * r.Next(6),
            SeedIndex: si);
    }

    private static Genome Mutate(Genome g, Random r, IReadOnlyList<(string, string, string)> fonts)
    {
        double J(double v, double amount, double lo, double hi) => Math.Clamp(v + (r.NextDouble() - 0.5) * 2 * amount, lo, hi);
        return r.Next(8) switch
        {
            0 => g with { BgSat = J(g.BgSat, 0.08, 0.1, 0.85), BgLight = J(g.BgLight, 0.03, 0.05, 0.25) },
            1 => g with { BgSpread = J(g.BgSpread, 0.03, 0.01, 0.2) },
            2 => g with { AccentSat = J(g.AccentSat, 0.08, 0.3, 1), AccentLight = J(g.AccentLight, 0.05, 0.25, 0.6) },
            3 => g with { Hue2 = g.Hue2 + (r.NextDouble() - 0.5) * 20 },
            4 => g with { TextTint = J(g.TextTint, 0.1, 0, 0.5) },
            5 => g with { FontSet = r.Next(fonts.Count) },
            6 => g with { SplitHeight = (float)Math.Round(J(g.SplitHeight, 1.5, 1, 8), 1), TimerHeight = (float)Math.Round(J(g.TimerHeight, 4, 50, 80)) },
            _ => g with { Hue = g.Hue + (r.NextDouble() - 0.5) * 8 },
        };
    }

    /// <summary>Darkest/lightest lightness at the given hue that reaches <paramref name="target"/> contrast on <paramref name="bg"/>.</summary>
    private static Rgb Legible(double hue, double sat, double startLight, Rgb bg, double target)
    {
        var dark = bg.Luminance < 0.4;
        for (double l = startLight; l is >= 0 and <= 1; l += dark ? 0.02 : -0.02)
        {
            var c = Rgb.FromHsl(hue, sat, l);
            if (Rgb.Contrast(c, bg) >= target) return c;
        }
        return dark ? new Rgb(255, 255, 255) : new Rgb(0, 0, 0);
    }

    private static LayoutTheme Evaluate(Genome g, IReadOnlyList<Rgb> seeds, IReadOnlyList<(string Text, string Times, string Timer)> fonts)
    {
        var notes = new List<string>();
        var bg1 = Rgb.FromHsl(g.Hue, g.BgSat, g.BgLight + g.BgSpread);
        var bg2 = Rgb.FromHsl(g.Harmony == ColorHarmony.Monochrome ? g.Hue : g.Hue2, g.BgSat * 0.85, g.BgLight);
        var rowsA = Rgb.FromHsl(g.Hue, g.BgSat * 0.9, g.BgLight + g.BgSpread * 0.6);
        var rowsB = Rgb.FromHsl(g.Hue, g.BgSat * 0.9, g.BgLight + g.BgSpread * 0.6 + 0.035);
        var title1 = Rgb.FromHsl(g.Hue, Math.Min(1, g.BgSat * 1.15), g.BgLight + g.BgSpread + 0.08);
        var title2 = Rgb.FromHsl(g.Hue2, Math.Min(1, g.BgSat * 1.1), g.BgLight + 0.03);
        var accentHue = g.Harmony == ColorHarmony.Monochrome ? g.Hue : g.Hue2;
        var cur1 = Rgb.FromHsl(accentHue, g.AccentSat, g.AccentLight);
        var cur2 = Rgb.FromHsl(accentHue, g.AccentSat, Math.Max(0.12, g.AccentLight - 0.2));
        var timer1 = Rgb.FromHsl(g.Hue, g.BgSat, Math.Max(0.03, g.BgLight - 0.02));
        var timer2 = Rgb.FromHsl(g.Hue2, g.BgSat * 0.9, g.BgLight + 0.05);
        var info1 = Rgb.FromHsl(g.Hue, g.BgSat * 0.9, g.BgLight + g.BgSpread * 0.5 + 0.05);
        var info2 = Rgb.FromHsl(g.Hue, g.BgSat * 0.9, g.BgLight + g.BgSpread * 0.5);
        var text = Rgb.FromHsl(g.Hue, g.TextTint, 0.96);

        // Delta colours: LiveSplit meanings, lightness tuned on the brighter split row.
        var rowRef = rowsB.Luminance > rowsA.Luminance ? rowsB : rowsA;
        var ahead = Legible(AheadHue, 0.75, 0.45, rowRef, 3.2);
        var aheadLosing = Legible(AheadHue, 0.45, 0.55, rowRef, 3.2);
        var behind = Legible(BehindHue, 0.85, 0.5, rowRef, 3.2);
        var behindGaining = Legible(BehindHue, 0.5, 0.6, rowRef, 3.2);
        var best = Legible(BestHue, 0.85, 0.5, rowRef, 3.5);
        var pb = Legible(PbHue, 0.9, 0.55, rowRef, 3.2);

        double score = 100;

        // Legibility.
        var surfaces = new[] { bg1, bg2, rowsA, rowsB, title1, title2, cur1, cur2, timer1, timer2, info1, info2 };
        var minText = surfaces.Min(s => Rgb.Contrast(text, s));
        if (minText < 4.5) { score -= (4.5 - minText) * 25; notes.Add($"Contraste del texto bajo ({minText:0.0}:1)"); }
        else score += Math.Min(6, (minText - 4.5) * 1.5);
        var deltas = new[] { ahead, behind, best, pb }.Min(c => Math.Min(Rgb.Contrast(c, rowsA), Rgb.Contrast(c, rowsB)));
        if (deltas < 3) score -= (3 - deltas) * 20;

        // Colour presence (the request: coloured backgrounds) without glare.
        var (_, s1, l1) = bg1.ToHsl();
        var chroma = s1 * (1 - Math.Abs(2 * l1 - 1));
        if (chroma < 0.05) score -= 12;
        if (chroma > 0.28) score -= (chroma - 0.28) * 80;

        // Hierarchy: current split visible against the rows; gradients visible but not harsh.
        var curDelta = Math.Abs(cur1.ToHsl().L - rowsA.ToHsl().L);
        if (curDelta < 0.12) score -= (0.12 - curDelta) * 150;
        var grad = Math.Abs(bg1.ToHsl().L - bg2.ToHsl().L);
        if (g.BgType != LayoutBackground.SolidColor && grad < 0.02) score -= 4;
        if (grad > 0.2) score -= (grad - 0.2) * 60;

        // Meaning: highlight must not read as "behind" (red) or "ahead" (green).
        var ah = accentHue % 360;
        var redness = 25 - Rgb.HueDistance(ah, BehindHue);
        if (redness > 0 && g.AccentSat > 0.55) score -= redness * 0.5;
        var greenness = 25 - Rgb.HueDistance(ah, AheadHue);
        if (greenness > 0 && g.AccentSat > 0.55) score -= greenness * 0.4;

        // Fidelity to the requested colours.
        var seed = seeds[(int)g.SeedIndex].ToHsl();
        score -= Rgb.HueDistance(g.Hue, seed.H) * 0.4;

        // Proportions: balanced row height and timer.
        if (g.SplitHeight is < 2 or > 7) score -= 3;

        var (ft, fs, fz) = fonts[Math.Clamp(g.FontSet, 0, fonts.Count - 1)];
        return new LayoutTheme
        {
            Background1 = bg1,
            Background2 = g.BgType == LayoutBackground.SolidColor ? bg1 : bg2,
            BackgroundType = g.BgType,
            Text = text,
            Separators = text.WithAlpha(40),
            ThinSeparators = text.WithAlpha(10),
            Ahead = ahead,
            AheadLosing = aheadLosing,
            Behind = behind,
            BehindGaining = behindGaining,
            BestSegment = best,
            PersonalBest = pb,
            NotRunning = Rgb.FromHsl(g.Hue, 0.1, 0.68),
            Title1 = title1,
            Title2 = title2,
            TitleGradient = g.TitleGradient,
            Splits1 = rowsA,
            Splits2 = rowsB,
            SplitsGradient = ComponentGradient.Alternating,
            CurrentSplitTop = cur1,
            CurrentSplitBottom = cur2,
            Timer1 = timer1,
            Timer2 = timer2,
            TimerGradient = ComponentGradient.Vertical,
            Info1 = info1,
            Info2 = info2,
            InfoGradient = ComponentGradient.Vertical,
            TextFont = ft,
            TimesFont = fs,
            TimerFont = fz,
            SplitHeight = g.SplitHeight,
            TimerHeight = g.TimerHeight,
            Width = g.Width,
            Score = Math.Round(Math.Clamp(score, 0, 100), 1),
            Notes = notes,
            Description = $"{HarmonyName(g.Harmony)} · fondo {LayoutBackgroundName(g.BgType)} · {ft}/{fz}",
        };
    }

    private static string HarmonyName(ColorHarmony h) => h switch
    {
        ColorHarmony.Analogous => "Análogos",
        ColorHarmony.Complementary => "Complementarios",
        ColorHarmony.SplitComplementary => "Complementarios divididos",
        ColorHarmony.Triadic => "Tríada",
        _ => "Monocromo",
    };

    private static string LayoutBackgroundName(LayoutBackground b) => b switch
    {
        LayoutBackground.VerticalGradient => "degradado vertical",
        LayoutBackground.HorizontalGradient => "degradado horizontal",
        _ => "liso",
    };

    private static string NameFor(Genome g)
    {
        var h = (g.Hue % 360 + 360) % 360;
        return h switch
        {
            < 15 or >= 345 => "Rojo",
            < 40 => "Naranja",
            < 65 => "Oro",
            < 160 => "Verde",
            < 200 => "Turquesa",
            < 250 => "Azul",
            < 290 => "Violeta",
            _ => "Magenta",
        };
    }
}
