namespace PdfPrint.Core.Reading;

public enum TextDirection { Unsure, Horizontal, Vertical, Mixed }

/// <summary>Neighbouring characters or patches of a page that run each way.</summary>
public readonly record struct DirectionVotes(int Vertical, int Horizontal);

/// <summary>A row of upright lines, as a box and its lines from right to left (left and right edges, in points).</summary>
public sealed record TextTier(PageBox Box, IReadOnlyList<(double Left, double Right)> Lines);

/// <param name="CharacterSize">Roughly the size of one character, in points.</param>
/// <param name="Title">A large horizontal heading above the text, if there is one.</param>
public sealed record VerticalLayout(double CharacterSize, IReadOnlyList<TextTier> Tiers, PageBox? Title);

/// <summary>
/// Beta: recognises vertical Japanese and finds its lines. Like <see cref="ColumnFinder"/> it works from
/// the picture of the page, helped by the order of the characters when the PDF has text.
/// </summary>
public static class VerticalTextFinder
{
    private const double PatchSize = 60; // points

    /// <summary>Prefers the PDF's own character order; falls back on the look of the page (scans).</summary>
    public static TextDirection Direction(DirectionVotes characters, PageInk ink)
    {
        var fromText = Verdict(characters, 40);
        return fromText != TextDirection.Unsure ? fromText : Verdict(Patches(ink), 8);
    }

    internal static TextDirection Verdict(DirectionVotes votes, int needed)
    {
        int total = votes.Vertical + votes.Horizontal;
        if (total < needed)
            return TextDirection.Unsure;
        double share = votes.Vertical / (double)total;
        return share >= 0.8 ? TextDirection.Vertical : share <= 0.2 ? TextDirection.Horizontal : TextDirection.Mixed;
    }

    /// <summary>In each patch, the gaps between lines are clearer than the gaps between characters.</summary>
    internal static DirectionVotes Patches(PageInk ink)
    {
        int size = (int)(PatchSize * ink.Scale), vertical = 0, horizontal = 0;
        if (size < 8)
            return default;
        for (int y = 0; y + size <= ink.Height; y += size)
            for (int x = 0; x + size <= ink.Width; x += size)
            {
                var cols = ink.ColumnProfile(x, y, x + size, y + size);
                double fill = cols.Sum() / (double)(size * size);
                if (fill is <= 0.04 or >= 0.6)
                    continue; // blank, or a picture
                double across = Spread(cols), down = Spread(ink.RowProfile(x, y, x + size, y + size));
                if (across > down * 1.15)
                    vertical++;
                else if (down > across * 1.15)
                    horizontal++;
            }
        return new DirectionVotes(vertical, horizontal);
    }

    private static double Spread(int[] values)
    {
        double mean = values.Average();
        return Math.Sqrt(values.Average(v => (v - mean) * (v - mean)));
    }

    public static VerticalLayout? Layout(PageInk ink)
    {
        if (ink.Bounds() is not { } b)
            return null;
        double s = ink.Scale;

        var widths = PageInk.Runs(ink.ColumnProfile(b.X0, b.Y0, b.X1, b.Y1), Math.Max(1, 0.004 * (b.Y1 - b.Y0)))
            .Select(r => r.End - r.Start).Where(w => w > 2 * s && w <= 30 * s).Order().ToList();
        double em = widths.Count > 0 ? widths[widths.Count / 2] : 10 * s;

        var bands = new List<(int Start, int End)>();
        foreach (var row in PageInk.Runs(ink.RowProfile(b.X0, b.Y0, b.X1, b.Y1), 1).Where(r => r.End - r.Start > s))
        {
            if (bands.Count > 0 && row.Start - bands[^1].End < 0.95 * em)
                bands[^1] = (bands[^1].Start, row.End);
            else
                bands.Add(row);
        }

        var tiers = new List<TextTier>();
        PageBox? title = null;
        foreach (var (start, end) in bands)
        {
            int top = b.Y0 + start, bottom = b.Y0 + end;
            if (end - start < 2.5 * em)
            {
                // Too short to hold upright lines: a heading if it's large and comes first.
                if (tiers.Count == 0 && title is null && end - start > 1.2 * em)
                    title = new PageBox(b.X0 / s, top / s, (b.X1 - b.X0) / s, (end - start) / s);
                continue;
            }
            var lines = Lines(ink, b.X0, top, b.X1, bottom, em);
            if (lines.Count > 0)
                tiers.Add(new TextTier(new PageBox(lines[^1].Left / s, top / s, (lines[0].Right - lines[^1].Left) / s, (end - start) / s),
                    lines.Select(l => (l.Left / s, l.Right / s)).ToList()));
        }
        return tiers.Count == 0 ? null : new VerticalLayout(em / s, tiers, title);
    }

    private static List<(double Left, double Right)> Lines(PageInk ink, int x0, int top, int x1, int bottom, double em)
    {
        var strips = PageInk.Runs(ink.ColumnProfile(x0, top, x1, bottom), 0)
            .Where(r => r.End - r.Start >= 0.15 * em).Reverse().ToList();
        var lines = new List<(double, double)>();
        for (int i = 0; i < strips.Count; i++)
        {
            var (start, end) = strips[i];
            // Furigana sits just to the right of the line it belongs to.
            if (end - start < 0.68 * em && i + 1 < strips.Count && start - strips[i + 1].End < 0.35 * em)
            {
                start = strips[i + 1].Start;
                i++;
            }
            lines.Add((x0 + start, x0 + end));
        }
        return lines;
    }
}
