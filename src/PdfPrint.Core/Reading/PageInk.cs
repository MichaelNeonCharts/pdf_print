using PdfPrint.Core.Pdf;

namespace PdfPrint.Core.Reading;

/// <summary>
/// Which pixels of a drawn page hold ink. Finding columns from the picture of the page, not from its
/// text, means that scans work too.
/// </summary>
public sealed class PageInk
{
    private readonly bool[] _ink;

    public int Width { get; }
    public int Height { get; }

    /// <summary>Pixels per point.</summary>
    public double Scale { get; }

    public PageInk(int width, int height, double scale, bool[] ink)
    {
        if (ink.Length != width * height)
            throw new ArgumentException("The ink array doesn't match the size.", nameof(ink));
        Width = width;
        Height = height;
        Scale = scale;
        _ink = ink;
    }

    public bool this[int x, int y] => _ink[y * Width + x];

    /// <summary>Pixels per point used to analyse a page: 2, or less for very large pages.</summary>
    public static double AnalysisScale(double pageWidth, double pageHeight) =>
        Math.Min(2.0, Math.Sqrt(8_000_000 / Math.Max(1, pageWidth * pageHeight)));

    /// <param name="contrast">How much darker than the paper (0-255) a pixel must be to count.</param>
    /// <param name="halve">Average 2×2 pixels and drop specks, which steadies noisy scans.</param>
    public static PageInk FromImage(PageImage image, double scale, int contrast, bool halve)
    {
        int w = image.Width, h = image.Height;
        var grey = new byte[w * h];
        for (int y = 0; y < h; y++)
        {
            int src = y * image.Stride, dst = y * w;
            for (int x = 0; x < w; x++, src += 4)
                grey[dst + x] = (byte)((image.Pixels[src] * 29 + image.Pixels[src + 1] * 150 + image.Pixels[src + 2] * 77) >> 8);
        }

        if (halve && w >= 2 && h >= 2)
        {
            int hw = w / 2, hh = h / 2;
            var half = new byte[hw * hh];
            for (int y = 0; y < hh; y++)
                for (int x = 0; x < hw; x++)
                {
                    int a = 2 * y * w + 2 * x;
                    half[y * hw + x] = (byte)((grey[a] + grey[a + 1] + grey[a + w] + grey[a + w + 1]) / 4);
                }
            (grey, w, h, scale) = (half, hw, hh, scale / 2);
        }

        int limit = PaperLevel(grey) - contrast;
        var ink = new bool[w * h];
        for (int i = 0; i < ink.Length; i++)
            ink[i] = grey[i] < limit;
        if (halve)
            ink = DropSpecks(ink, w, h);
        return new PageInk(w, h, scale, ink);
    }

    /// <summary>The paper is the common bright shade: white, or the grey or cream of a scan.</summary>
    private static int PaperLevel(byte[] grey)
    {
        var histogram = new int[256];
        foreach (byte g in grey)
            histogram[g]++;
        long left = grey.Length / 5;
        for (int level = 255; level > 0; level--)
        {
            left -= histogram[level];
            if (left < 0)
                return level;
        }
        return 0;
    }

    private static bool[] DropSpecks(bool[] ink, int w, int h)
    {
        var clean = new bool[ink.Length];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (!ink[y * w + x])
                    continue;
                int near = 0;
                for (int yy = Math.Max(0, y - 1); yy <= Math.Min(h - 1, y + 1); yy++)
                    for (int xx = Math.Max(0, x - 1); xx <= Math.Min(w - 1, x + 1); xx++)
                        if (ink[yy * w + xx])
                            near++;
                clean[y * w + x] = near >= 4;
            }
        return clean;
    }

    /// <summary>Ink pixels in each pixel column of a box.</summary>
    internal int[] ColumnProfile(int x0, int y0, int x1, int y1)
    {
        var profile = new int[x1 - x0];
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                if (_ink[y * Width + x])
                    profile[x - x0]++;
        return profile;
    }

    /// <summary>Ink pixels in each pixel row of a box.</summary>
    internal int[] RowProfile(int x0, int y0, int x1, int y1)
    {
        var profile = new int[y1 - y0];
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
                if (_ink[y * Width + x])
                    profile[y - y0]++;
        return profile;
    }

    /// <summary>The part of the page that holds ink, in pixels, or null for a blank page.</summary>
    internal (int X0, int Y0, int X1, int Y1)? Bounds()
    {
        var cols = Runs(ColumnProfile(0, 0, Width, Height), 1);
        var rows = Runs(RowProfile(0, 0, Width, Height), 1);
        if (cols.Count == 0 || rows.Count == 0)
            return null;
        return (cols[0].Start, rows[0].Start, cols[^1].End, rows[^1].End);
    }

    /// <summary>Stretches where the profile is above a limit.</summary>
    internal static List<(int Start, int End)> Runs(int[] profile, double above)
    {
        var runs = new List<(int, int)>();
        int start = -1;
        for (int i = 0; i <= profile.Length; i++)
        {
            bool on = i < profile.Length && profile[i] > above;
            if (on && start < 0)
                start = i;
            else if (!on && start >= 0)
            {
                runs.Add((start, i));
                start = -1;
            }
        }
        return runs;
    }
}
