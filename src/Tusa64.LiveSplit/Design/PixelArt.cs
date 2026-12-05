namespace Tusa64.LiveSplit.Design;

/// <summary>The split icons of the pixel layout. Original TUSA64 artwork (not taken from any game).</summary>
public enum PixelIcon
{
    /// <summary>Gold star on a night badge: the game icon of the Title component.</summary>
    Game,
    /// <summary>Key on a purple badge ("Bowser in the Dark World").</summary>
    DarkKey,
    /// <summary>Key on a red-orange badge ("Bowser in the Fire Sea").</summary>
    FireKey,
    /// <summary>Gold star on a sky-blue badge ("Bowser in the Sky", the last split).</summary>
    SkyStar,
    /// <summary>Down arrow ("Basement").</summary>
    Down,
    /// <summary>Up arrow ("Upstairs").</summary>
    Up,
    /// <summary>Clock ("Tippy").</summary>
    Clock,
    /// <summary>Plain gem for any other split.</summary>
    Gem,
}

/// <summary>
/// Pixel art drawn from character grids (16 × 16 art, scaled up with nearest neighbour so it stays sharp) and
/// encoded as PNG with <see cref="PngWriter"/>. Everything here is original artwork made for TUSA64.
/// </summary>
public static class PixelArt
{
    public const int ArtSize = 16;
    /// <summary>Icons are stored at 32 × 32 (each art pixel = 2 × 2), the size the pixel layout draws them at.</summary>
    public const int IconScale = 2;

    private static readonly string[] Badge =
    {
        "..KKKKKKKKKKKK..",
        ".KhhhhhhhhhhhhK.",
        "KhhBBBBBBBBBBBbK",
        "KhBBBBBBBBBBBBbK",
        "KhBBBBBBBBBBBBbK",
        "KhBBBBBBBBBBBBbK",
        "KhBBBBBBBBBBBBbK",
        "KhBBBBBBBBBBBBbK",
        "KhBBBBBBBBBBBBbK",
        "KhBBBBBBBBBBBBbK",
        "KhBBBBBBBBBBBBbK",
        "KhBBBBBBBBBBBBbK",
        "KhBBBBBBBBBBBBbK",
        "KhBBBBBBBBBBBbbK",
        ".KbbbbbbbbbbbbK.",
        "..KKKKKKKKKKKK..",
    };

    private static readonly string[] Key =
    {
        "................",
        "................",
        "................",
        "....KKKK........",
        "...KYYYYK.......",
        "..KYWWyYYK......",
        "..KYW..yYKKKKKK.",
        "..KYy..yYYYYYYYK",
        "..KYYyyYYyyyyyyK",
        "...KYYYYKKyyKy.K",
        "....KKKK..KyK.K.",
        "...........K....",
        "................",
        "................",
        "................",
        "................",
    };

    private static readonly string[] FireKey =
    {
        "................",
        "................",
        "................",
        "....KKKK........",
        "...KYYYYK.......",
        "..KYWWyYYK......",
        "..KYW..yYKKKKKK.",
        "..KYy..yYYYYYYYK",
        "..KYYyyYYyyyyyyK",
        "...KYYYYKKyyKy.K",
        "....KKKK..KyK.K.",
        "..F.....F..K..F.",
        "..FF...FFF...FF.",
        "..FOF.FFOFF.FOF.",
        "................",
        "................",
    };

    private static readonly string[] Star =
    {
        "................",
        ".......KK.......",
        "......KYYK......",
        "......KWYK......",
        ".....KYWYYK.....",
        ".KKKKKYWYYyKKKK.",
        ".KYWWYYYYYYYYyK.",
        "..KYYYYYYYYYyK..",
        "...KYYYYYYYyK...",
        "....KYYYYYYK....",
        "...KYYYYYYYYK...",
        "...KYYyKKyYYK...",
        "..KYyK....KyYK..",
        "..KyK......KyK..",
        "..KK........KK..",
        "................",
    };

    private static readonly string[] GameStar =
    {
        "................",
        ".......KK.......",
        "...W..KYYK......",
        "..WWW.KWYK......",
        "...W.KYWYYK.....",
        ".KKKKKYWYYyKKKK.",
        ".KYWWYYYYYYYYyK.",
        "..KYYYYYYYYYyK..",
        "...KYYYYYYYyK...",
        "....KYYYYYYK..W.",
        "...KYYYYYYYYK...",
        "...KYYyKKyYYK...",
        "..KYyK....KyYK..",
        "..KyK......KyK..",
        "..KK........KK..",
        "................",
    };

    private static readonly string[] ArrowDown =
    {
        "................",
        "................",
        "......KKKK......",
        "......KWAK......",
        "......KWAK......",
        "......KWAK......",
        "...KKKKWAKKKK...",
        "...KWWWWAAAAK...",
        "....KWAAAAAK....",
        ".....KAAAAK.....",
        "......KAAK......",
        ".......KK.......",
        "................",
        "................",
        "................",
        "................",
    };

    private static readonly string[] Clock =
    {
        "................",
        "................",
        ".....KKKKKK.....",
        "....KWWWWWWK....",
        "...KWWWKWWWWK...",
        "...KWWWKWWWWK...",
        "...KWWWKWWWWK...",
        "...KWWWKKKKWK...",
        "...KWWWWWWWWK...",
        "...KWWWWWWWWK...",
        "....KWWWWWWK....",
        ".....KKKKKK.....",
        "................",
        "................",
        "................",
        "................",
    };

    private static readonly string[] Gem =
    {
        "................",
        "................",
        "................",
        ".....KKKKKK.....",
        "....KWWAAAAK....",
        "...KWAAAAAAAK...",
        "...KKKKKKKKKK...",
        "....KAAAAAAK....",
        ".....KAAAAK.....",
        "......KAAK......",
        ".......KK.......",
        "................",
        "................",
        "................",
        "................",
        "................",
    };

    private static readonly Rgb Outline = new(26, 16, 40);

    private static Dictionary<char, Rgb> Palette(Rgb badge, Rgb badgeDark, Rgb badgeLight) => new()
    {
        ['K'] = Outline,
        ['B'] = badge,
        ['b'] = badgeDark,
        ['h'] = badgeLight,
        ['Y'] = new(255, 210, 63),
        ['y'] = new(201, 138, 27),
        ['W'] = new(255, 250, 230),
        ['A'] = new(236, 236, 248),
        ['F'] = new(255, 150, 40),
        ['O'] = new(255, 230, 120),
    };

    private static readonly Dictionary<char, Rgb> Night = Palette(new(36, 24, 72), new(20, 12, 44), new(70, 50, 130));
    private static readonly Dictionary<char, Rgb> Purple = Palette(new(84, 40, 140), new(52, 22, 92), new(140, 90, 210));
    private static readonly Dictionary<char, Rgb> Fire = Palette(new(196, 56, 28), new(128, 30, 14), new(255, 124, 56));
    private static readonly Dictionary<char, Rgb> Sky = Palette(new(40, 110, 210), new(20, 60, 140), new(110, 180, 255));
    private static readonly Dictionary<char, Rgb> Green = Palette(new(48, 130, 90), new(24, 80, 52), new(110, 200, 140));
    private static readonly Dictionary<char, Rgb> Teal = Palette(new(28, 128, 140), new(14, 76, 88), new(90, 200, 210));
    private static readonly Dictionary<char, Rgb> Rose = Palette(new(176, 52, 112), new(110, 26, 70), new(240, 110, 170));

    /// <summary>The 16 × 16 art of an icon, badge included: one character per pixel ('.' = transparent).</summary>
    public static string[] Art(PixelIcon icon)
    {
        var symbol = icon switch
        {
            PixelIcon.Game => GameStar,
            PixelIcon.DarkKey => Key,
            PixelIcon.FireKey => FireKey,
            PixelIcon.SkyStar => Star,
            PixelIcon.Down => ArrowDown,
            PixelIcon.Up => Enumerable.Reverse(ArrowDown).ToArray(),
            PixelIcon.Clock => Clock,
            _ => Gem,
        };
        var rows = new string[ArtSize];
        for (int y = 0; y < ArtSize; y++)
        {
            var row = new char[ArtSize];
            for (int x = 0; x < ArtSize; x++) row[x] = symbol[y][x] != '.' ? symbol[y][x] : Badge[y][x];
            rows[y] = new string(row);
        }
        return rows;
    }

    private static Dictionary<char, Rgb> PaletteOf(PixelIcon icon) => icon switch
    {
        PixelIcon.Game => Night,
        PixelIcon.DarkKey => Purple,
        PixelIcon.FireKey => Fire,
        PixelIcon.SkyStar => Sky,
        PixelIcon.Down => Green,
        PixelIcon.Up => Teal,
        PixelIcon.Clock => Sky,
        _ => Rose,
    };

    /// <summary>The icon as a 32 × 32 PNG.</summary>
    public static byte[] IconPng(PixelIcon icon, int scale = IconScale)
    {
        var art = Art(icon);
        var palette = PaletteOf(icon);
        int size = ArtSize * scale;
        var rgba = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                char c = art[y / scale][x / scale];
                if (c == '.') continue;
                var p = palette[c];
                int i = (y * size + x) * 4;
                rgba[i] = p.R; rgba[i + 1] = p.G; rgba[i + 2] = p.B; rgba[i + 3] = 255;
            }
        return PngWriter.Encode(size, size, rgba);
    }

    /// <summary>The icon of a split, chosen by its name (the SM64 split names TUSA64 creates; anything else gets the gem).</summary>
    public static PixelIcon IconFor(string segmentName)
    {
        var n = segmentName.Trim().ToLowerInvariant();
        if (n.Contains("dark world") || n == "bitdw" || n == "bowser 1") return PixelIcon.DarkKey;
        if (n.Contains("fire sea") || n == "bitfs" || n == "bowser 2") return PixelIcon.FireKey;
        if (n.Contains("in the sky") || n == "bits" || n == "bowser 3" || n.Contains("grand star")) return PixelIcon.SkyStar;
        if (n.Contains("basement") || n == "bmt" || n.Contains("sótano")) return PixelIcon.Down;
        if (n.Contains("upstairs") || n == "ups" || n.Contains("arriba")) return PixelIcon.Up;
        if (n.Contains("tippy") || n.Contains("clock") || n == "ttc") return PixelIcon.Clock;
        return PixelIcon.Gem;
    }

    /// <summary>
    /// A night-sky background: a dithered purple gradient (4 × 4 Bayer), twinkling stars and two rows of hills, in
    /// blocks of <paramref name="pixel"/> screen pixels. Deterministic (fixed seed), so the same size gives the same image.
    /// </summary>
    public static byte[] NightSkyPng(int width, int height, int pixel = 2)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
        int cols = (width + pixel - 1) / pixel, rows = (height + pixel - 1) / pixel;
        var art = new Rgb[cols, rows];

        Rgb[] bands =
        {
            new(10, 6, 26), new(16, 10, 40), new(26, 14, 58), new(40, 20, 78), new(58, 28, 96), new(80, 36, 112),
        };
        int[,] bayer = { { 0, 8, 2, 10 }, { 12, 4, 14, 6 }, { 3, 11, 1, 9 }, { 15, 7, 13, 5 } };
        for (int y = 0; y < rows; y++)
        {
            double t = (double)y / Math.Max(1, rows - 1) * (bands.Length - 1);
            int band = Math.Min((int)t, bands.Length - 2);
            double frac = t - band;
            for (int x = 0; x < cols; x++)
                art[x, y] = frac * 16 > bayer[y & 3, x & 3] + 0.5 ? bands[band + 1] : bands[band];
        }

        // Stars: fixed-seed LCG, denser at the top.
        uint seed = 0x7A5A64u;
        uint Next() { seed = seed * 1664525u + 1013904223u; return seed >> 8; }
        int count = cols * rows / 70;
        var star = new Rgb(255, 250, 230);
        var dim = new Rgb(170, 150, 220);
        for (int i = 0; i < count; i++)
        {
            int x = (int)(Next() % (uint)cols);
            int y = (int)(Next() % (uint)rows);
            if (Next() % 100 < y * 100 / rows) continue; // fewer near the bottom
            uint kind = Next() % 12;
            art[x, y] = kind < 8 ? dim : star;
            if (kind >= 11 && x > 0 && y > 0 && x < cols - 1 && y < rows - 1)
            {
                art[x - 1, y] = art[x + 1, y] = art[x, y - 1] = art[x, y + 1] = dim; // twinkle
            }
        }

        // Hills: two silhouettes from a few sines, quantized to the block grid.
        void Hills(double baseFraction, double amplitude, double phase, Rgb colour, Rgb rim)
        {
            for (int x = 0; x < cols; x++)
            {
                double u = (double)x / cols;
                double h = Math.Sin(u * 7.1 + phase) * 0.55 + Math.Sin(u * 13.7 + phase * 2) * 0.3 + Math.Sin(u * 3.3 + phase / 2) * 0.15;
                int top = (int)Math.Round(rows * (1 - baseFraction) - h * amplitude * rows);
                top = Math.Clamp(top, 0, rows);
                for (int y = top; y < rows; y++) art[x, y] = y == top ? rim : colour;
            }
        }
        Hills(0.16, 0.035, 0.6, new Rgb(30, 16, 52), new Rgb(70, 40, 110));
        Hills(0.09, 0.025, 2.3, new Rgb(16, 8, 30), new Rgb(44, 24, 72));

        var rgba = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var p = art[x / pixel, y / pixel];
                int i = (y * width + x) * 4;
                rgba[i] = p.R; rgba[i + 1] = p.G; rgba[i + 2] = p.B; rgba[i + 3] = 255;
            }
        return PngWriter.Encode(width, height, rgba);
    }
}
