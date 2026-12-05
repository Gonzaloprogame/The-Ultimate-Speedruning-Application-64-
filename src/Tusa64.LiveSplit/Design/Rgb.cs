using System.Globalization;

namespace Tusa64.LiveSplit.Design;

/// <summary>An sRGB colour with alpha, plus the colour maths the layout designer needs (HSL, WCAG contrast).</summary>
public readonly record struct Rgb(byte R, byte G, byte B, byte A = 255)
{
    /// <summary>LiveSplit's XML format: <c>Color.ToArgb().ToString("X8")</c>, e.g. FF0F0F0F.</summary>
    public string ToArgbHex() => $"{A:X2}{R:X2}{G:X2}{B:X2}";

    public string ToCssHex() => $"#{R:X2}{G:X2}{B:X2}";

    public static Rgb ParseArgbHex(string hex)
    {
        var v = uint.Parse(hex.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return hex.TrimStart('#').Length <= 6
            ? new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v)
            : new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v, (byte)(v >> 24));
    }

    public Rgb WithAlpha(byte a) => this with { A = a };

    /// <summary>Hue 0..360, saturation and lightness 0..1.</summary>
    public static Rgb FromHsl(double h, double s, double l, byte a = 255)
    {
        h = ((h % 360) + 360) % 360;
        s = Math.Clamp(s, 0, 1);
        l = Math.Clamp(l, 0, 1);
        var c = (1 - Math.Abs(2 * l - 1)) * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = l - c / 2;
        var (r, g, b) = (int)(h / 60) switch
        {
            0 => (c, x, 0d),
            1 => (x, c, 0d),
            2 => (0d, c, x),
            3 => (0d, x, c),
            4 => (x, 0d, c),
            _ => (c, 0d, x),
        };
        static byte To(double v) => (byte)Math.Clamp(Math.Round(v * 255), 0, 255);
        return new Rgb(To(r + m), To(g + m), To(b + m), a);
    }

    public (double H, double S, double L) ToHsl()
    {
        double r = R / 255d, g = G / 255d, b = B / 255d;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2, d = max - min;
        if (d < 1e-9) return (0, 0, l);
        double s = d / (1 - Math.Abs(2 * l - 1));
        double h = max == r ? 60 * (((g - b) / d) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
        return ((h + 360) % 360, s, l);
    }

    /// <summary>WCAG 2.x relative luminance.</summary>
    public double Luminance
    {
        get
        {
            static double Ch(byte c)
            {
                var v = c / 255d;
                return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Ch(R) + 0.7152 * Ch(G) + 0.0722 * Ch(B);
        }
    }

    /// <summary>WCAG contrast ratio (1..21) of two opaque colours.</summary>
    public static double Contrast(Rgb a, Rgb b)
    {
        double l1 = a.Luminance, l2 = b.Luminance;
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    /// <summary>This colour drawn over an opaque <paramref name="under"/> (alpha compositing).</summary>
    public Rgb Over(Rgb under)
    {
        var a = A / 255d;
        static byte Mix(byte top, byte bottom, double t) => (byte)Math.Round(top * t + bottom * (1 - t));
        return new Rgb(Mix(R, under.R, a), Mix(G, under.G, a), Mix(B, under.B, a));
    }

    public static Rgb Lerp(Rgb a, Rgb b, double t) => new(
        (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t),
        (byte)Math.Round(a.B + (b.B - a.B) * t), (byte)Math.Round(a.A + (b.A - a.A) * t));

    /// <summary>Smallest angle between two hues, 0..180.</summary>
    public static double HueDistance(double h1, double h2)
    {
        var d = Math.Abs(h1 - h2) % 360;
        return d > 180 ? 360 - d : d;
    }

    public override string ToString() => ToArgbHex();
}
