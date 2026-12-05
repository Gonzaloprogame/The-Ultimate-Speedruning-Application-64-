namespace Tusa64.LiveSplit.Design;

/// <summary>Dominant colours of an image (k-means on RGB), to build a layout that matches a picture, overlay or wallpaper.</summary>
public static class PaletteExtractor
{
    /// <param name="pixels">Opaque pixels; the caller decodes and downsamples the image (a few thousand pixels are enough).</param>
    /// <returns>Up to <paramref name="k"/> colours, most "useful" first (frequent and colourful; near-greys last).</returns>
    public static IReadOnlyList<Rgb> Dominant(IReadOnlyList<Rgb> pixels, int k = 5, int iterations = 12, int seed = 1)
    {
        if (pixels.Count == 0) return Array.Empty<Rgb>();
        var rng = new Random(seed);
        k = Math.Min(k, pixels.Count);
        var centers = new (double R, double G, double B)[k];
        // Farthest-point initialisation: a random pixel, then each next centre is the pixel farthest from the chosen ones,
        // so small but distinct colour areas get a centre too.
        var first = pixels[rng.Next(pixels.Count)];
        centers[0] = (first.R, first.G, first.B);
        var minDist = new double[pixels.Count];
        Array.Fill(minDist, double.MaxValue);
        for (int c = 1; c < k; c++)
        {
            int far = 0;
            for (int i = 0; i < pixels.Count; i++)
            {
                var p = pixels[i];
                double dr = p.R - centers[c - 1].R, dg = p.G - centers[c - 1].G, db = p.B - centers[c - 1].B;
                minDist[i] = Math.Min(minDist[i], dr * dr + dg * dg + db * db);
                if (minDist[i] > minDist[far]) far = i;
            }
            centers[c] = (pixels[far].R, pixels[far].G, pixels[far].B);
        }
        var assign = new int[pixels.Count];
        for (int it = 0; it < iterations; it++)
        {
            for (int i = 0; i < pixels.Count; i++)
            {
                var p = pixels[i];
                int bestJ = 0;
                double bestD = double.MaxValue;
                for (int j = 0; j < k; j++)
                {
                    double dr = p.R - centers[j].R, dg = p.G - centers[j].G, db = p.B - centers[j].B;
                    var d = dr * dr + dg * dg + db * db;
                    if (d < bestD) { bestD = d; bestJ = j; }
                }
                assign[i] = bestJ;
            }
            var sums = new (double R, double G, double B, int N)[k];
            for (int i = 0; i < pixels.Count; i++)
            {
                var s = sums[assign[i]];
                sums[assign[i]] = (s.R + pixels[i].R, s.G + pixels[i].G, s.B + pixels[i].B, s.N + 1);
            }
            for (int j = 0; j < k; j++)
                if (sums[j].N > 0) centers[j] = (sums[j].R / sums[j].N, sums[j].G / sums[j].N, sums[j].B / sums[j].N);
        }
        var counts = new int[k];
        foreach (var a in assign) counts[a]++;
        return Enumerable.Range(0, k)
            .Where(j => counts[j] > 0)
            .Select(j => (Color: new Rgb((byte)centers[j].R, (byte)centers[j].G, (byte)centers[j].B), Share: counts[j] / (double)pixels.Count))
            .Select(x => (x.Color, Weight: x.Share * (0.25 + Colorfulness(x.Color))))
            .OrderByDescending(x => x.Weight)
            .Select(x => x.Color)
            .ToList();
    }

    private static double Colorfulness(Rgb c)
    {
        var (_, s, l) = c.ToHsl();
        return s * (1 - Math.Abs(2 * l - 1));
    }
}
