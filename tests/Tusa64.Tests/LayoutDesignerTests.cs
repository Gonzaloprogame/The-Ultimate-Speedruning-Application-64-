using System.Xml.Linq;
using Tusa64.LiveSplit;
using Tusa64.LiveSplit.Design;

namespace Tusa64.Tests;

public class LayoutDesignerTests
{
    // Fonts exactly as stored in LiveSplit 1.8.37's DefaultLayout.lsl (LiveSplit.View/Resources).
    private const string SegoeBold16 = "AAEAAAD/////AQAAAAAAAAAMAgAAAFFTeXN0ZW0uRHJhd2luZywgVmVyc2lvbj00LjAuMC4wLCBDdWx0dXJlPW5ldXRyYWwsIFB1YmxpY0tleVRva2VuPWIwM2Y1ZjdmMTFkNTBhM2EFAQAAABNTeXN0ZW0uRHJhd2luZy5Gb250BAAAAAROYW1lBFNpemUFU3R5bGUEVW5pdAEABAQLGFN5c3RlbS5EcmF3aW5nLkZvbnRTdHlsZQIAAAAbU3lzdGVtLkRyYXdpbmcuR3JhcGhpY3NVbml0AgAAAAIAAAAGAwAAAAhTZWdvZSBVSQAAgEEF/P///xhTeXN0ZW0uRHJhd2luZy5Gb250U3R5bGUBAAAAB3ZhbHVlX18ACAIAAAABAAAABfv///8bU3lzdGVtLkRyYXdpbmcuR3JhcGhpY3NVbml0AQAAAAd2YWx1ZV9fAAgCAAAAAgAAAAs=";
    private const string CenturyGothicBold = "AAEAAAD/////AQAAAAAAAAAMAgAAAFFTeXN0ZW0uRHJhd2luZywgVmVyc2lvbj00LjAuMC4wLCBDdWx0dXJlPW5ldXRyYWwsIFB1YmxpY0tleVRva2VuPWIwM2Y1ZjdmMTFkNTBhM2EFAQAAABNTeXN0ZW0uRHJhd2luZy5Gb250BAAAAAROYW1lBFNpemUFU3R5bGUEVW5pdAEABAQLGFN5c3RlbS5EcmF3aW5nLkZvbnRTdHlsZQIAAAAbU3lzdGVtLkRyYXdpbmcuR3JhcGhpY3NVbml0AgAAAAIAAAAGAwAAAA5DZW50dXJ5IEdvdGhpYwAAL0IF/P///xhTeXN0ZW0uRHJhd2luZy5Gb250U3R5bGUBAAAAB3ZhbHVlX18ACAIAAAABAAAABfv///8bU3lzdGVtLkRyYXdpbmcuR3JhcGhpY3NVbml0AQAAAAd2YWx1ZV9fAAgCAAAAAgAAAAs=";
    private const string SegoeRegular16 = "AAEAAAD/////AQAAAAAAAAAMAgAAAFFTeXN0ZW0uRHJhd2luZywgVmVyc2lvbj00LjAuMC4wLCBDdWx0dXJlPW5ldXRyYWwsIFB1YmxpY0tleVRva2VuPWIwM2Y1ZjdmMTFkNTBhM2EFAQAAABNTeXN0ZW0uRHJhd2luZy5Gb250BAAAAAROYW1lBFNpemUFU3R5bGUEVW5pdAEABAQLGFN5c3RlbS5EcmF3aW5nLkZvbnRTdHlsZQIAAAAbU3lzdGVtLkRyYXdpbmcuR3JhcGhpY3NVbml0AgAAAAIAAAAGAwAAAAhTZWdvZSBVSQAAgEEF/P///xhTeXN0ZW0uRHJhd2luZy5Gb250U3R5bGUBAAAAB3ZhbHVlX18ACAIAAAAAAAAABfv///8bU3lzdGVtLkRyYXdpbmcuR3JhcGhpY3NVbml0AQAAAAd2YWx1ZV9fAAgCAAAAAgAAAAs=";

    [Fact]
    public void FontsMatchLiveSplitDefaultLayoutByteForByte()
    {
        Assert.Equal(SegoeBold16, new LiveSplitFont("Segoe UI", 16, FontWeightStyle.Bold).ToBase64());
        Assert.Equal(CenturyGothicBold, new LiveSplitFont("Century Gothic", 43.75f, FontWeightStyle.Bold).ToBase64());
        Assert.Equal(SegoeRegular16, new LiveSplitFont("Segoe UI", 16).ToBase64());
    }

    [Fact]
    public void ColourMaths()
    {
        Assert.Equal(21, Rgb.Contrast(new Rgb(0, 0, 0), new Rgb(255, 255, 255)), 1);
        Assert.Equal("FF0F0F0F", new Rgb(15, 15, 15).ToArgbHex());
        Assert.Equal(new Rgb(0x16, 0xA6, 0xFF), Rgb.ParseArgbHex("FF16A6FF"));
        var c = Rgb.FromHsl(210, 0.8, 0.4);
        var (h, s, l) = c.ToHsl();
        Assert.Equal(210, h, 0);
        Assert.Equal(0.8, s, 1);
        Assert.Equal(0.4, l, 1);
    }

    private static readonly LayoutSpec Sm64_16 = new()
    {
        GameName = "Super Mario 64", CategoryName = "16 Star",
        Segments = new[] { "Bowser in the Dark World", "Bowser in the Fire Sea", "Bowser in the Sky" },
    };

    [Fact]
    public void DesignsAreLegibleColouredAndDistinct()
    {
        var designs = LayoutDesigner.Design(new DesignRequest { Count = 6, Candidates = 1500, RefineSteps = 100, RandomSeed = 42 });
        Assert.Equal(6, designs.Count);
        foreach (var t in designs)
        {
            foreach (var bg in new[] { t.Background1, t.Splits1, t.Splits2, t.Title1, t.Title2, t.CurrentSplitTop, t.Timer1, t.Info1 })
                Assert.True(Rgb.Contrast(t.Text, bg) >= 4.5, $"{t.Name}: text {t.Text} on {bg}");
            foreach (var d in new[] { t.Ahead, t.Behind, t.BestSegment, t.PersonalBest })
                Assert.True(Rgb.Contrast(d, t.Splits2) >= 3, $"{t.Name}: delta {d} on {t.Splits2}");
            Assert.True(t.Background1.ToHsl().S > 0.1, $"{t.Name}: background should be coloured");
        }
        Assert.True(designs.Select(d => d.Background1).Distinct().Count() == designs.Count);
        // Deterministic for a given seed.
        var again = LayoutDesigner.Design(new DesignRequest { Count = 6, Candidates = 1500, RefineSteps = 100, RandomSeed = 42 });
        Assert.Equal(designs.Select(d => d.Background1), again.Select(d => d.Background1));
    }

    [Fact]
    public void FollowsRequestedColour()
    {
        var blue = new Rgb(0x1E, 0x88, 0xE5);
        var t = LayoutDesigner.Design(new DesignRequest { Seeds = new[] { blue }, Count = 3, Candidates = 1000, RefineSteps = 50, RandomSeed = 7 });
        Assert.All(t, d => Assert.True(Rgb.HueDistance(d.Background1.ToHsl().H, blue.ToHsl().H) < 25, d.Background1.ToString()));
    }

    [Fact]
    public void OnlyInstalledFontsAreUsed()
    {
        var t = LayoutDesigner.Design(new DesignRequest { Count = 4, Candidates = 400, RefineSteps = 20, RandomSeed = 3, InstalledFonts = new[] { "Verdana", "Arial" } });
        Assert.All(t, d => Assert.Equal("Verdana", d.TextFont));
    }

    [Fact]
    public void WrittenLayoutHasNoBlankRowsAndReadsBack()
    {
        using var tmp = new TempDir();
        var theme = LayoutDesigner.Design(new DesignRequest { Count = 1, Candidates = 300, RefineSteps = 10, RandomSeed = 1 })[0];
        var path = tmp.File("generated.lsl");
        LayoutWriter.Save(theme, Sm64_16, path);

        var info = LayoutLibrary.Read(path);
        Assert.Equal(new[] { "LiveSplit.Title.dll", "LiveSplit.Splits.dll", "LiveSplit.Timer.dll", "LiveSplit.PreviousSegment.dll", "LiveSplit.SumOfBest.dll" }, info.Components);
        var doc = XDocument.Load(path);
        var layout = doc.Root!;
        Assert.Equal("1.6.1", (string?)layout.Attribute("version"));
        var splits = layout.Element("Components")!.Elements("Component").Single(c => (string?)c.Element("Path") == "LiveSplit.Splits.dll").Element("Settings")!;
        Assert.Equal("3", (string?)splits.Element("VisualSplitCount"));
        Assert.Equal("False", (string?)splits.Element("ShowBlankSplits"));
        Assert.Equal(2, splits.Element("Columns")!.Elements("Settings").Count());
        Assert.Equal(theme.Background1.ToArgbHex(), (string?)layout.Element("Settings")!.Element("BackgroundColor"));
        // Height fits the content: title + 3 rows + timer + 2 info rows (no stretched empty space).
        var h = int.Parse((string)layout.Element("VerticalHeight")!);
        Assert.InRange(h, 36 + 3 * 25 + theme.TimerHeight + 62, 36 + 3 * 33 + theme.TimerHeight + 62 + 2);
        // Fonts written as CDATA base64 that round-trip.
        var timerFont = layout.Element("Settings")!.Element("TimerFont")!;
        Assert.IsType<XCData>(timerFont.FirstNode);
        Assert.Equal(new LiveSplitFont(theme.TimerFont, 43.75f, FontWeightStyle.Bold).ToBase64(), timerFont.Value);
    }

    [Fact]
    public void PaletteFromPixels()
    {
        var px = Enumerable.Repeat(new Rgb(200, 30, 30), 600).Concat(Enumerable.Repeat(new Rgb(20, 20, 20), 300)).Concat(Enumerable.Repeat(new Rgb(30, 90, 220), 100)).ToList();
        var pal = PaletteExtractor.Dominant(px, 3);
        Assert.Equal(3, pal.Count);
        Assert.True(pal[0].R > 150 && pal[0].G < 80, pal[0].ToString()); // the red dominates and is colourful
        Assert.Contains(pal, c => c.B > 150);
    }

    /// <summary>CI: writes a set of generated layouts for tools/LiveSplitRender, which loads them with the real LiveSplit.</summary>
    [Fact]
    public void ExportSamplesForLiveSplitCheck()
    {
        var dir = Environment.GetEnvironmentVariable("TUSA64_LAYOUT_SAMPLES");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        var designs = LayoutDesigner.Design(new DesignRequest { Count = 6, RandomSeed = 2026 });
        foreach (var t in designs) LayoutWriter.Save(t, Sm64_16, Path.Combine(dir, t.Name + ".lsl"));
        var seeded = LayoutDesigner.Design(new DesignRequest { Seeds = new[] { new Rgb(0xC6, 0x28, 0x28) }, Count = 1, RandomSeed = 5 })[0];
        LayoutWriter.Save(seeded, Sm64_16 with { CategoryName = "70 Star", Segments = new[] { "Bowser in the Dark World", "Basement", "Bowser in the Fire Sea", "Upstairs", "Bowser in the Sky" }, ShowBestPossibleTime = true },
            Path.Combine(dir, "70 Star - " + seeded.Name + ".lsl"));

        // The pixel layout, with a splits file next to it carrying the pixel icons (the renderer loads it with LiveSplit's own parser).
        foreach (var (category, segments) in new[]
        {
            ("16 Star", new[] { "Bowser in the Dark World", "Bowser in the Fire Sea", "Bowser in the Sky" }),
            ("120 Star", new[] { "Bowser in the Dark World", "Basement", "Bowser in the Fire Sea", "Upstairs", "Tippy", "Bowser in the Sky" }),
        })
        {
            var spec = Sm64_16 with { CategoryName = category, Segments = segments, SingleLineTitle = false };
            var name = Path.Combine(dir, "Pixel - " + category);
            LayoutWriter.Save(PixelLayout.Theme(spec), spec, name + ".lsl");
            var splits = SplitsFile.Create("Super Mario 64", category, segments);
            PixelLayout.ApplyIcons(splits, replaceOtherIcons: false);
            SplitsFile.Save(splits, name + ".lss");
        }
    }
}
