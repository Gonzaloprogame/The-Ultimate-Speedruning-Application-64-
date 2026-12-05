using System.IO.Compression;
using System.Xml.Linq;
using Tusa64.LiveSplit;
using Tusa64.LiveSplit.Design;

namespace Tusa64.Tests;

public class PixelLayoutTests
{
    // First 156 bytes of a segment icon written by LiveSplit (livesplit-core tests/run_files/"Celeste - Any% (1.2.1.5).lss"):
    // everything before the array length. Only the length and the PNG differ between images.
    private const string RealBitmapHead =
        "0001000000ffffffff01000000000000000c020000005153797374656d2e44726177696e672c2056657273696f6e3d342e302e302e302c2043" +
        "756c747572653d6e65757472616c2c205075626c69634b6579546f6b656e3d6230336635663766313164353061336105010000001553797374" +
        "656d2e44726177696e672e4269746d617001000000044461746107020200000009030000000f03000000";

    private static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint c = 0xFFFFFFFF;
        foreach (var b in data)
        {
            c ^= b;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        }
        return c ^ 0xFFFFFFFF;
    }

    /// <summary>Minimal PNG reader for the tests: checks every chunk CRC and inflates IDAT (filter 0 only).</summary>
    private static (int W, int H, byte[] Rgba) DecodePng(byte[] png)
    {
        Assert.True(png.AsSpan(0, 8).SequenceEqual(PngWriter.Signature));
        int pos = 8, w = 0, h = 0;
        using var idat = new MemoryStream();
        while (pos < png.Length)
        {
            int len = (png[pos] << 24) | (png[pos + 1] << 16) | (png[pos + 2] << 8) | png[pos + 3];
            string type = System.Text.Encoding.ASCII.GetString(png, pos + 4, 4);
            var data = png.AsSpan(pos + 8, len);
            uint crc = Crc32(png.AsSpan(pos + 4, 4 + len));
            uint stored = (uint)((png[pos + 8 + len] << 24) | (png[pos + 9 + len] << 16) | (png[pos + 10 + len] << 8) | png[pos + 11 + len]);
            Assert.Equal(stored, crc);
            if (type == "IHDR")
            {
                w = (data[0] << 24) | (data[1] << 16) | (data[2] << 8) | data[3];
                h = (data[4] << 24) | (data[5] << 16) | (data[6] << 8) | data[7];
                Assert.Equal(8, data[8]);
                Assert.Equal(6, data[9]);
            }
            if (type == "IDAT") idat.Write(data);
            pos += 12 + len;
            if (type == "IEND") break;
        }
        Assert.Equal(png.Length, pos);
        idat.Position = 0;
        using var z = new ZLibStream(idat, CompressionMode.Decompress);
        using var raw = new MemoryStream();
        z.CopyTo(raw);
        var bytes = raw.ToArray();
        Assert.Equal(h * (1 + w * 4), bytes.Length);
        var rgba = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        {
            Assert.Equal(0, bytes[y * (1 + w * 4)]);
            Array.Copy(bytes, y * (1 + w * 4) + 1, rgba, y * w * 4, w * 4);
        }
        return (w, h, rgba);
    }

    [Fact]
    public void PngWriterRoundTrips()
    {
        var rgba = new byte[3 * 2 * 4];
        for (int i = 0; i < rgba.Length; i++) rgba[i] = (byte)(i * 11);
        var png = PngWriter.Encode(3, 2, rgba);
        var (w, h, back) = DecodePng(png);
        Assert.Equal((3, 2), (w, h));
        Assert.Equal(rgba, back);
        Assert.Equal((3, 2), PngWriter.ReadSize(png));
    }

    [Fact]
    public void ImagesUseLiveSplitsBitmapRecordAndLiveSplitCoreFindsThePng()
    {
        var png = PixelArt.IconPng(PixelIcon.DarkKey);
        var blob = LiveSplitImage.Serialize(png);

        Assert.Equal(RealBitmapHead, Convert.ToHexString(blob, 0, 156).ToLowerInvariant());
        Assert.Equal(png.Length, BitConverter.ToInt32(blob, 156));
        Assert.Equal(0x02, blob[160]);
        Assert.Equal(png, blob[161..^1]);
        Assert.Equal(0x0B, blob[^1]);

        // livesplit-core: skip 212 base64 characters, then drop 2 bytes and the last one.
        Assert.Equal(png, LiveSplitImage.ExtractPng(LiveSplitImage.ToBase64(png)));
        Assert.Null(LiveSplitImage.ExtractPng(""));
    }

    [Fact]
    public void IconsAre32PixelArtWithSharpEdges()
    {
        foreach (var icon in Enum.GetValues<PixelIcon>())
        {
            var art = PixelArt.Art(icon);
            Assert.Equal(16, art.Length);
            Assert.All(art, r => Assert.Equal(16, r.Length));
            var (w, h, rgba) = DecodePng(PixelArt.IconPng(icon));
            Assert.Equal((32, 32), (w, h));
            // Every art pixel is a solid 2 × 2 block, fully opaque or fully transparent.
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    int i = (y * 32 + x) * 4, j = ((y & ~1) * 32 + (x & ~1)) * 4;
                    Assert.Equal(rgba.AsSpan(j, 4).ToArray(), rgba.AsSpan(i, 4).ToArray());
                    Assert.True(rgba[i + 3] is 0 or 255);
                }
        }
        Assert.Equal(PixelIcon.DarkKey, PixelArt.IconFor("Bowser in the Dark World"));
        Assert.Equal(PixelIcon.FireKey, PixelArt.IconFor("Bowser in the Fire Sea"));
        Assert.Equal(PixelIcon.SkyStar, PixelArt.IconFor("Bowser in the Sky"));
        Assert.Equal(PixelIcon.Down, PixelArt.IconFor("Basement"));
        Assert.Equal(PixelIcon.Up, PixelArt.IconFor("Upstairs"));
        Assert.Equal(PixelIcon.Clock, PixelArt.IconFor("Tippy"));
        Assert.Equal(PixelIcon.Gem, PixelArt.IconFor("Lobby"));
    }

    [Fact]
    public void NightSkyIsDeterministicAndSized()
    {
        var a = PixelArt.NightSkyPng(320, 400);
        Assert.Equal(a, PixelArt.NightSkyPng(320, 400));
        var (w, h, rgba) = DecodePng(a);
        Assert.Equal((320, 400), (w, h));
        Assert.All(Enumerable.Range(0, w * h), i => Assert.Equal(255, rgba[i * 4 + 3]));
    }

    private static readonly LayoutSpec Sm64_120 = new()
    {
        GameName = "Super Mario 64", CategoryName = "120 Star",
        Segments = new[] { "Bowser in the Dark World", "Basement", "Bowser in the Fire Sea", "Upstairs", "Tippy", "Bowser in the Sky" },
    };

    [Fact]
    public void PixelLayoutUsesPixelFontsIconsAndItsOwnBackground()
    {
        var spec = PixelLayout.Adjust(Sm64_120 with { SingleLineTitle = false });
        var theme = PixelLayout.Theme(spec);
        var doc = LayoutWriter.Build(theme, spec);
        var settings = doc.Root!.Element("Settings")!;

        Assert.Equal("Image", settings.Element("BackgroundType")!.Value);
        var png = LiveSplitImage.ExtractPng(settings.Element("BackgroundImage")!.Value);
        Assert.NotNull(png);
        Assert.Equal((theme.Width, int.Parse(doc.Root.Element("VerticalHeight")!.Value)), PngWriter.ReadSize(png!));

        Assert.Equal(new LiveSplitFont("VT323", 22).ToBase64(), settings.Element("TextFont")!.Value);
        Assert.Equal(new LiveSplitFont("VT323", 50).ToBase64(), settings.Element("TimerFont")!.Value);

        var title = doc.Descendants("Component").Single(c => c.Element("Path")!.Value == "LiveSplit.Title.dll").Element("Settings")!;
        Assert.Equal("True", title.Element("OverrideTitleFont")!.Value);
        Assert.Equal("True", title.Element("SingleLine")!.Value);
        Assert.Equal(new LiveSplitFont("Press Start 2P", 16).ToBase64(), title.Element("TitleFont")!.Value);

        var splits = doc.Descendants("Component").Single(c => c.Element("Path")!.Value == "LiveSplit.Splits.dll").Element("Settings")!;
        Assert.Equal("32", splits.Element("IconSize")!.Value);
        Assert.Equal("True", splits.Element("DisplayIcons")!.Value);
        Assert.Equal("True", splits.Element("AutomaticAbbreviations")!.Value);
        Assert.Equal("6", splits.Element("VisualSplitCount")!.Value);

        // Without the picture it falls back to the gradient (and never writes BackgroundType Image without an image).
        var plain = LayoutWriter.Build(PixelLayout.Theme(Sm64_120, withBackground: false), Sm64_120);
        Assert.Equal("VerticalGradient", plain.Root!.Element("Settings")!.Element("BackgroundType")!.Value);
        Assert.True(plain.Root.Element("Settings")!.Element("BackgroundImage")!.IsEmpty);
    }

    [Fact]
    public void IconsGoIntoTheSplitsWithoutTouchingTimesOrTheRunnersOwnIcons()
    {
        var doc = SplitsFile.Create("Super Mario 64", "120 Star", Sm64_120.Segments);
        var basement = doc.Descendants("Segment").Single(s => s.Element("Name")!.Value == "Basement");
        basement.Element("Icon")!.ReplaceNodes(new XCData("own-icon"));
        basement.Element("BestSegmentTime")!.Add(new XElement("RealTime", "00:01:02.3000000"));

        var changes = PixelLayout.ApplyIcons(doc, replaceOtherIcons: false);
        Assert.Equal(5, changes.SegmentIconsSet);
        Assert.Equal(1, changes.SegmentIconsKept);
        Assert.True(changes.GameIconSet);
        Assert.Equal("own-icon", basement.Element("Icon")!.Value);
        Assert.Equal("00:01:02.3000000", basement.Element("BestSegmentTime")!.Element("RealTime")!.Value);

        var sky = doc.Descendants("Segment").Single(s => s.Element("Name")!.Value == "Bowser in the Sky");
        Assert.Equal(PixelArt.IconPng(PixelIcon.SkyStar), LiveSplitImage.ExtractPng(sky.Element("Icon")!.Value));
        Assert.Equal(PixelArt.IconPng(PixelIcon.Game), LiveSplitImage.ExtractPng(doc.Root!.Element("GameIcon")!.Value));
        Assert.IsType<XCData>(sky.Element("Icon")!.FirstNode);

        // Running it again changes nothing; replacing the runner's icons is opt-in.
        Assert.False(PixelLayout.ApplyIcons(doc, replaceOtherIcons: false).Any);
        var forced = PixelLayout.ApplyIcons(doc, replaceOtherIcons: true);
        Assert.Equal(1, forced.SegmentIconsSet);
        Assert.Equal(PixelArt.IconPng(PixelIcon.Down), LiveSplitImage.ExtractPng(basement.Element("Icon")!.Value));
    }
}
