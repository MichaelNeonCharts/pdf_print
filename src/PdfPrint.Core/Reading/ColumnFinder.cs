namespace PdfPrint.Core.Reading;

/// <summary>A box on a page, in points from the top left.</summary>
public readonly record struct PageBox(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
}

/// <summary>A part of a page to read in one go: one text column, or something that spans the page.</summary>
public sealed record ReadingBlock(PageBox Box, bool IsColumn);

/// <summary>
/// Finds text columns by looking for white gaps in the picture of a page. Pure: ink in, blocks out in
/// reading order (down each column, left to right, then whatever comes below).
/// </summary>
public static class ColumnFinder
{
    // All in points unless said otherwise.
    private const double MinGutter = 8;
    private const double MinColumnShare = 0.18;   // of the page width
    private const double MaxWidthRatio = 1.35;    // widest column against narrowest
    private const double MinColumnHeight = 70;
    private const int MaxColumns = 4;

    /// <param name="likeNeighbours">
    /// The pages around this one are two-page spreads, so treat it as one even if it holds no running text.
    /// </param>
    public static IReadOnlyList<ReadingBlock> Find(PageInk ink, bool likeNeighbours = false)
    {
        ink = ink.WithoutSpecks();
        if (SpreadFinder.Find(ink, likeNeighbours) is { } spread)
            return spread;
        if (ink.Bounds() is not { } b)
            return [];

        double s = ink.Scale;
        var bands = PageInk.Runs(ink.RowProfile(b.X0, 0, b.X1, ink.Height), 1).Where(r => r.End - r.Start > 2 * s).ToList();
        if (bands.Count == 0)
            return [];
        var sums = new RowSums(ink, b.X0, b.X1);
        var found = new List<(int Top, int Bottom, List<(int Start, int End)>? Columns)>();

        for (int i = 0; i < bands.Count;)
        {
            // The tallest stretch from here down that splits into columns.
            int last = -1;
            List<(int, int)>? columns = null;
            for (int j = bands.Count - 1; j >= i; j--)
            {
                if (bands[j].End - bands[i].Start <= MinColumnHeight * s)
                    break;
                columns = Split(ink, sums, b.X0, bands[i].Start, bands[j].End);
                if (columns is not null)
                {
                    last = j;
                    break;
                }
            }

            if (columns is not null)
            {
                found.Add((bands[i].Start, bands[last].End, columns));
                i = last + 1;
                continue;
            }

            if (found.Count > 0 && found[^1].Columns is null)
                found[^1] = (found[^1].Top, bands[i].End, null);
            else
                found.Add((bands[i].Start, bands[i].End, null));
            i++;
        }

        // Next to columns, a single line at the very top or bottom is a page number or running head.
        if (found.Any(f => f.Columns is not null))
            found.RemoveAll(f => f.Columns is null && f.Bottom - f.Top < 14 * s
                                 && (f.Top < 0.08 * ink.Height || f.Bottom > 0.92 * ink.Height));
        else if (NarrowColumn(ink, b.X0, b.X1) is { } only)
            return [only];

        var blocks = new List<ReadingBlock>();
        foreach (var (top, bottom, columns) in found)
        {
            if (columns is null)
                blocks.Add(new ReadingBlock(ToBox(b.X0, top, b.X1, bottom, s), false));
            else
                blocks.AddRange(columns.Select(c => new ReadingBlock(ToBox(c.Start, top, c.End, bottom, s), true)));
        }
        return blocks;
    }

    /// <summary>All the text of a page in one narrow column, as at the end of a two-column article.</summary>
    private static ReadingBlock? NarrowColumn(PageInk ink, int left, int right)
    {
        double s = ink.Scale;
        if (TextRows(ink, left, right) is not { } rows || rows.Bottom - rows.Top < MinColumnHeight * s
            || ink.Bounds(left, rows.Top, right, rows.Bottom) is not { } b || b.X1 - b.X0 >= 0.6 * ink.Width
            || FullRows(ink, b.X0, rows.Top, b.X1, rows.Bottom) < 20 * s)
            return null;
        return new ReadingBlock(ToBox(b.X0, b.Y0, b.X1, b.Y1, s), true);
    }

    /// <summary>Where the text between two edges starts and ends, without a page number or running head.</summary>
    internal static (int Top, int Bottom)? TextRows(PageInk ink, int left, int right)
    {
        double s = ink.Scale, height = ink.Height;
        var rows = PageInk.Runs(ink.RowProfile(left, 0, right, ink.Height), 1).Where(r => r.End - r.Start > 2 * s).ToList();
        bool OneLine((int Start, int End) row) => row.End - row.Start < 14 * s;

        if (rows.Count > 0 && OneLine(rows[^1]) && rows[^1].End > 0.88 * height
            && (rows.Count == 1 || rows[^1].Start - rows[^2].End >= 8 * s))
            rows.RemoveAt(rows.Count - 1);
        if (rows.Count > 0 && OneLine(rows[0]) && rows[0].Start < 0.08 * height)
            rows.RemoveAt(0);
        return rows.Count > 0 ? (rows[0].Start, rows[^1].End) : null;
    }

    /// <summary>
    /// Pixel rows where words run on, without a gap wider than a space, for most of a box. Running text has
    /// many; tables have none.
    /// </summary>
    internal static int FullRows(PageInk ink, int x0, int y0, int x1, int y1)
    {
        double gap = 14 * ink.Scale;
        int full = 0;
        for (int y = y0; y < y1; y++)
        {
            int start = -1, end = 0, longest = 0;
            for (int x = x0; x < x1; x++)
            {
                if (!ink[x, y])
                    continue;
                if (start < 0 || x - end >= gap)
                    start = x;
                end = x + 1;
                longest = Math.Max(longest, end - start);
            }
            if (longest > 0.75 * (x1 - x0))
                full++;
        }
        return full;
    }

    /// <summary>Splits a page into a number of columns that the user chose. Empty ones are left out.</summary>
    public static IReadOnlyList<ReadingBlock> SplitEvenly(PageInk ink, int count)
    {
        ink = ink.WithoutSpecks();
        if (count == 2 && SpreadFinder.Find(ink, likeNeighbours: true) is { } spread)
            return spread;
        if (ink.Bounds() is not { } b)
            return [];
        double s = ink.Scale;
        if (count == 1)
            return [new ReadingBlock(ToBox(b.X0, b.Y0, b.X1, b.Y1, s), true)];

        // Equal margins, so that a page with only one column filled is still cut in the right places.
        int left = Math.Min(b.X0, ink.Width - b.X1), width = ink.Width - 2 * left;
        var profile = ink.ColumnProfile(left, b.Y0, left + width, b.Y1);
        var edges = new List<int> { 0 };
        for (int i = 1; i < count; i++)
        {
            // Move the cut to the emptiest place near the even split.
            int even = (int)((double)width * i / count), reach = (int)(width * 0.08);
            var near = Enumerable.Range(even - reach, 2 * reach + 1).Where(x => x > 0 && x < width).ToList();
            int least = near.Min(x => profile[x]);
            edges.Add(near.Where(x => profile[x] == least).MinBy(x => Math.Abs(x - even)));
        }
        edges.Add(width);

        var blocks = new List<ReadingBlock>();
        for (int i = 0; i < count; i++)
        {
            int x0 = left + edges[i], x1 = left + edges[i + 1];
            if (ink.Count(x0, b.Y0, x1, b.Y1) >= 100 * s * s && ink.Bounds(x0, b.Y0, x1, b.Y1) is { } c)
                blocks.Add(new ReadingBlock(ToBox(c.X0, c.Y0, c.X1, c.Y1, s), true));
        }
        return blocks;
    }

    private static List<(int Start, int End)>? Split(PageInk ink, RowSums sums, int left, int top, int bottom) =>
        Split(ink, sums.Profile(top, bottom), left, top, bottom);

    /// <summary>The columns in a box, or null if it isn't running text in two or more of them.</summary>
    internal static List<(int Start, int End)>? Split(PageInk ink, int[] profile, int left, int top, int bottom)
    {
        double s = ink.Scale;
        // Ignore a stray mark or two in a gutter, and thin rules between columns.
        var strips = PageInk.Runs(profile, Math.Max(1, (bottom - top) * 0.004)).Where(r => r.End - r.Start > 3 * s).ToList();
        if (strips.Count == 0)
            return null;

        var columns = new List<(int Start, int End)> { strips[0] };
        foreach (var strip in strips.Skip(1))
        {
            if (strip.Start - columns[^1].End < MinGutter * s)
                columns[^1] = (columns[^1].Start, strip.End);
            else
                columns.Add(strip);
        }
        if (columns.Count is < 2 or > MaxColumns)
            return null;

        // On half a spread, measure against the half.
        double space = profile.Length > 0.6 * ink.Width ? ink.Width : profile.Length;
        int narrowest = columns.Min(c => c.End - c.Start), widest = columns.Max(c => c.End - c.Start);
        if (narrowest < MinColumnShare * space || widest > MaxWidthRatio * narrowest)
            return null;
        if (!columns.All(c => IsRunningText(ink, left + c.Start, top, left + c.End, bottom)))
            return null;
        return columns.Select(c => (left + c.Start, left + c.End)).ToList();
    }

    /// <summary>
    /// Running text fills most of its column on most lines. The cells of a table don't, and neither does text
    /// that makes room for a picture or a diagram.
    /// </summary>
    private static bool IsRunningText(PageInk ink, int x0, int top, int x1, int bottom)
    {
        double s = ink.Scale;
        int lines = 0, full = 0;
        foreach (var row in PageInk.Runs(ink.RowProfile(x0, top, x1, bottom), 0))
        {
            int height = row.End - row.Start;
            if (height <= 2 * s)
                continue;
            lines++;
            // Words with ordinary spaces between them count as one stretch.
            double space = Math.Max(8 * s, 1.2 * Math.Min(height, 12 * s));
            int start = -1, end = 0, longest = 0;
            foreach (var word in PageInk.Runs(ink.ColumnProfile(x0, top + row.Start, x1, top + row.End), 0))
            {
                if (start < 0 || word.Start - end >= space)
                    start = word.Start;
                end = word.End;
                longest = Math.Max(longest, end - start);
            }
            if (longest > 0.75 * (x1 - x0))
                full++;
        }
        return lines >= 6 && full >= 0.5 * lines;
    }

    internal static PageBox ToBox(int x0, int y0, int x1, int y1, double s) => new(x0 / s, y0 / s, (x1 - x0) / s, (y1 - y0) / s);

    /// <summary>Running totals, so that the profile of any band of rows is quick to get.</summary>
    private sealed class RowSums
    {
        private readonly int _width;
        private readonly int[] _sums;

        public RowSums(PageInk ink, int x0, int x1)
        {
            _width = x1 - x0;
            _sums = new int[(ink.Height + 1) * _width];
            for (int y = 0; y < ink.Height; y++)
                for (int x = 0; x < _width; x++)
                    _sums[(y + 1) * _width + x] = _sums[y * _width + x] + (ink[x0 + x, y] ? 1 : 0);
        }

        public int[] Profile(int top, int bottom)
        {
            var profile = new int[_width];
            for (int x = 0; x < _width; x++)
                profile[x] = _sums[bottom * _width + x] - _sums[top * _width + x];
            return profile;
        }
    }
}
