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

    /// <summary>
    /// Without the dirt of a scan: marks of up to 5 points with next to nothing around them. Full stops and
    /// the dots on letters stay, because they have letters beside them.
    /// </summary>
    internal PageInk WithoutSpecks()
    {
        int size = (int)Math.Round(5 * Scale), reach = (int)Math.Round(10 * Scale);
        return Without((labels, mark) =>
        {
            if (mark.Width > size || mark.Height > size)
                return false;
            int near = 0;
            for (int y = Math.Max(0, mark.Y0 - reach); y < Math.Min(Height, mark.Y1 + reach); y++)
                for (int x = Math.Max(0, mark.X0 - reach); x < Math.Min(Width, mark.X1 + reach); x++)
                    if (labels[y * Width + x] is var label && label != 0 && label != mark.Label && ++near >= 12)
                        return false;
            return true;
        });
    }

    /// <summary>Only marks as large as a word or a picture, without tall streaks such as the shadow of a book's spine.</summary>
    internal PageInk WordsOnly() => Without((_, mark) =>
        mark.Width < 5 * Scale || mark.Height < 4 * Scale || (mark.Height > 60 * Scale && mark.Width < 40 * Scale));

    private readonly record struct Mark(int Label, int X0, int Y0, int X1, int Y1)
    {
        public int Width => X1 - X0;
        public int Height => Y1 - Y0;
    }

    /// <summary>Labels connected marks and leaves out those that match.</summary>
    private PageInk Without(Func<int[], Mark, bool> leaveOut)
    {
        var labels = new int[_ink.Length];
        var marks = new List<Mark>();
        var open = new Stack<int>();
        for (int start = 0; start < _ink.Length; start++)
        {
            if (!_ink[start] || labels[start] != 0)
                continue;
            int label = marks.Count + 1, x0 = Width, y0 = Height, x1 = 0, y1 = 0;
            labels[start] = label;
            open.Push(start);
            while (open.TryPop(out int at))
            {
                int x = at % Width, y = at / Width;
                (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x + 1), Math.Max(y1, y + 1));
                for (int yy = Math.Max(0, y - 1); yy <= Math.Min(Height - 1, y + 1); yy++)
                    for (int xx = Math.Max(0, x - 1); xx <= Math.Min(Width - 1, x + 1); xx++)
                    {
                        int next = yy * Width + xx;
                        if (_ink[next] && labels[next] == 0)
                        {
                            labels[next] = label;
                            open.Push(next);
                        }
                    }
            }
            marks.Add(new Mark(label, x0, y0, x1, y1));
        }

        var gone = new bool[marks.Count + 1];
        foreach (var mark in marks)
            gone[mark.Label] = leaveOut(labels, mark);
        var kept = new bool[_ink.Length];
        for (int i = 0; i < kept.Length; i++)
            kept[i] = _ink[i] && !gone[labels[i]];
        return new PageInk(Width, Height, Scale, kept);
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
    internal (int X0, int Y0, int X1, int Y1)? Bounds() => Bounds(0, 0, Width, Height);

    /// <summary>The part of a box that holds ink, ignoring rows and columns with no more than a few pixels.</summary>
    internal (int X0, int Y0, int X1, int Y1)? Bounds(int x0, int y0, int x1, int y1, int above = 1)
    {
        var cols = Runs(ColumnProfile(x0, y0, x1, y1), above);
        var rows = Runs(RowProfile(x0, y0, x1, y1), above);
        if (cols.Count == 0 || rows.Count == 0)
            return null;
        return (x0 + cols[0].Start, y0 + rows[0].Start, x0 + cols[^1].End, y0 + rows[^1].End);
    }

    internal int Count(int x0, int y0, int x1, int y1) => ColumnProfile(x0, y0, x1, y1).Sum();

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
