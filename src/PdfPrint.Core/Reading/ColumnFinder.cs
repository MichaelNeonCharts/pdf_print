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

    public static IReadOnlyList<ReadingBlock> Find(PageInk ink)
    {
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

    /// <summary>Splits the inked part of a page into a number of columns that the user chose.</summary>
    public static IReadOnlyList<ReadingBlock> SplitEvenly(PageInk ink, int count)
    {
        if (ink.Bounds() is not { } b)
            return [];
        double width = b.X1 - b.X0;
        var profile = ink.ColumnProfile(b.X0, b.Y0, b.X1, b.Y1);
        var edges = new List<int> { 0 };
        for (int i = 1; i < count; i++)
        {
            // Move the cut to the emptiest place near the even split.
            int even = (int)(width * i / count), reach = (int)(width * 0.08);
            int least = Enumerable.Range(even - reach, 2 * reach + 1).Where(x => x > 0 && x < profile.Length).Min(x => profile[x]);
            var best = Enumerable.Range(even - reach, 2 * reach + 1)
                .Where(x => x > 0 && x < profile.Length && profile[x] == least)
                .OrderBy(x => Math.Abs(x - even)).First();
            edges.Add(best);
        }
        edges.Add((int)width);
        return Enumerable.Range(0, count)
            .Select(i => new ReadingBlock(ToBox(b.X0 + edges[i], b.Y0, b.X0 + edges[i + 1], b.Y1, ink.Scale), true))
            .ToList();
    }

    private static List<(int Start, int End)>? Split(PageInk ink, RowSums sums, int left, int top, int bottom)
    {
        double s = ink.Scale;
        // Ignore a stray mark or two in a gutter, and thin rules between columns.
        var strips = PageInk.Runs(sums.Profile(top, bottom), Math.Max(1, (bottom - top) * 0.004))
            .Where(r => r.End - r.Start > 3 * s).ToList();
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

        int narrowest = columns.Min(c => c.End - c.Start), widest = columns.Max(c => c.End - c.Start);
        if (narrowest < MinColumnShare * ink.Width || widest > MaxWidthRatio * narrowest)
            return null;

        // Running text fills most of its column on most lines; the cells of a table don't.
        foreach (var (start, end) in columns)
        {
            int x0 = left + start, x1 = left + end, lines = 0, full = 0;
            foreach (var row in PageInk.Runs(ink.RowProfile(x0, top, x1, bottom), 0))
            {
                if (row.End - row.Start <= 2 * s)
                    continue;
                lines++;
                var inked = PageInk.Runs(ink.ColumnProfile(x0, top + row.Start, x1, top + row.End), 0);
                if (inked[^1].End - inked[0].Start > 0.75 * (x1 - x0))
                    full++;
            }
            if (lines < 6 || full < 0.5 * lines)
                return null;
        }
        return columns.Select(c => (left + c.Start, left + c.End)).ToList();
    }

    private static PageBox ToBox(int x0, int y0, int x1, int y1, double s) => new(x0 / s, y0 / s, (x1 - x0) / s, (y1 - y0) / s);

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
