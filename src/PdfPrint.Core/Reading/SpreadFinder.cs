namespace PdfPrint.Core.Reading;

/// <summary>
/// Scans of an open book: a landscape page with two book pages side by side. Each half is read as a column of
/// its own and a blank half is skipped. Copes with dirt, with the dark shadow of the spine, and with diagrams
/// beside the text, none of which leave the clean white gap that <see cref="ColumnFinder"/> looks for.
/// </summary>
internal static class SpreadFinder
{
    /// <param name="ink">The page, already without specks.</param>
    /// <param name="likeNeighbours">Accept a page without running text, such as one full of diagrams.</param>
    /// <returns>The halves that hold something, or null if this isn't a spread.</returns>
    public static IReadOnlyList<ReadingBlock>? Find(PageInk ink, bool likeNeighbours)
    {
        if (Gutter(ink) is not { } cut)
            return null;

        var words = ink.WordsOnly();
        var blocks = new List<ReadingBlock>();
        int fullRows = 0;
        foreach (bool right in new[] { false, true })
        {
            if (Half(ink, words, cut, right) is not { } half)
                continue;
            fullRows = Math.Max(fullRows, ColumnFinder.FullRows(ink, half.X0, half.Y0, half.X1, half.Y1));
            // A book page can have columns too.
            var columns = ColumnFinder.Split(ink, ink.ColumnProfile(half.X0, half.Y0, half.X1, half.Y1), half.X0, half.Y0, half.Y1)
                ?? [(half.X0, half.X1)];
            blocks.AddRange(columns.Select(c => new ReadingBlock(ColumnFinder.ToBox(c.Start, half.Y0, c.End, half.Y1, ink.Scale), true)));
        }
        return blocks.Count > 0 && (likeNeighbours || fullRows >= 20 * ink.Scale) ? blocks : null;
    }

    /// <summary>Whether the page is landscape with a gap from top to bottom near the middle.</summary>
    public static bool HasGutter(PageInk ink) => Gutter(ink) is not null;

    private static int? Gutter(PageInk ink)
    {
        int width = ink.Width;
        if (width < 1.15 * ink.Height)
            return null;

        var profile = ink.ColumnProfile(0, 0, width, ink.Height).Select(n => n / (double)ink.Height).ToArray();
        int from = (int)(0.42 * width), to = (int)(0.58 * width), gap = Math.Max(1, (int)Math.Round(4 * ink.Scale));
        // Compared with the text beside it, because a curved line or some dirt can reach into the gap.
        double text = Math.Max(Median(profile[(int)(0.1 * width)..(int)(0.4 * width)]), Median(profile[(int)(0.6 * width)..(int)(0.9 * width)]));
        double emptiest = Enumerable.Range(from, to - from).Min(x => profile.AsSpan(x, gap).ToArray().Max());
        if (emptiest > 0.35 * text)
            return null;

        // The middle of the widest stretch that is about as empty.
        (int Start, int End) best = (from, from);
        for (int x = from; x < to; x++)
        {
            int start = x;
            while (x < to && profile[x] <= emptiest + 0.005)
                x++;
            if (x - start > best.End - best.Start)
                best = (start, x);
        }
        return (best.Start + best.End) / 2;
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values.Length == 0 ? 0 : (values[(values.Length - 1) / 2] + values[values.Length / 2]) / 2;
    }

    /// <summary>The text on one side of the gap, or null if that side is blank.</summary>
    private static (int X0, int Y0, int X1, int Y1)? Half(PageInk ink, PageInk words, int cut, bool right)
    {
        double s = ink.Scale;
        int x0 = right ? cut : 0, x1 = right ? ink.Width : cut;
        // The spine's shadow runs the whole height, so the strip beside it says nothing about where the text ends.
        int strip = (int)Math.Round(30 * s);
        int inner0 = right ? cut + strip : 0, inner1 = right ? ink.Width : cut - strip;
        if (ColumnFinder.TextRows(words, inner0, inner1) is not { } rows)
            return null;
        var (top, bottom) = rows;

        // A last line of one short word can sit in that strip or be too small to count as a word.
        int below = Math.Min(ink.Height, bottom + (int)Math.Round(16 * s));
        if (below > bottom)
        {
            var strays = Enumerable.Range(bottom, below - bottom)
                .Select(y => Enumerable.Range(x0, x1 - x0).Count(x => words[x, y] || (x >= inner0 && x < inner1 && ink[x, y]))).ToArray();
            var last = PageInk.Runs(strays, 1).Where(r => r.End - r.Start >= 4 * s).ToList();
            if (last.Count > 0)
                bottom += last[^1].End;
        }

        // So can the number above a chapter's title.
        if (top > 0.1 * ink.Height)
        {
            int above = Math.Max(0, top - (int)Math.Round(30 * s));
            var number = PageInk.Runs(ink.RowProfile(inner0, above, inner1, top), 1).Where(r => r.End - r.Start >= 5 * s).ToList();
            if (number.Count > 0)
                top = above + number[0].Start;
        }

        if (words.Count(inner0, top, inner1, bottom) < 100 * s * s)
            return null;
        return ink.Bounds(x0, top, x1, bottom, above: 2) is { } b ? (b.X0, top, b.X1, bottom) : null;
    }
}
