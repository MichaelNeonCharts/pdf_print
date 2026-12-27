namespace PdfPrint.Core.Reading;

/// <summary>
/// One Page Down position: the point of the page to put at the top left of the window, and the scale in
/// window units per point.
/// </summary>
public readonly record struct ReadingStop(double X, double Y, double Scale);

/// <summary>
/// Turns what was found on a page into the positions that Page Down steps through. Page Up walks the same
/// list backwards. Pure, so that the paging is easy to test.
/// </summary>
public static class ReadingStops
{
    /// <summary>White space kept around a column, in points.</summary>
    public const double Margin = 6;

    private const double Overlap = 18;            // points repeated from one screen to the next
    private const double MaxCharacterSize = 40;   // window units; vertical text needn't be larger to start with

    /// <summary>Down each block in turn, with the block filling the window's width.</summary>
    public static IReadOnlyList<ReadingStop> ForBlocks(IReadOnlyList<ReadingBlock> blocks, double pageWidth, double pageHeight,
        double viewWidth, double viewHeight)
    {
        var stops = new List<ReadingStop>();
        foreach (var block in blocks)
        {
            // Something that spans the page is shown with the page's own margins.
            var box = block.IsColumn
                ? new PageBox(block.Box.X - Margin, block.Box.Y - Margin, block.Box.Width + 2 * Margin, block.Box.Height + 2 * Margin)
                : new PageBox(0, block.Box.Y - Margin, pageWidth, block.Box.Height + 2 * Margin);
            AddDown(stops, box, viewWidth / box.Width, viewHeight);
        }
        return stops.Count > 0 ? stops : ForWholePage(pageWidth, pageHeight, viewWidth, viewHeight);
    }

    /// <summary>The fallback: the page fits the window's width and moves a screen at a time.</summary>
    public static IReadOnlyList<ReadingStop> ForWholePage(double pageWidth, double pageHeight, double viewWidth, double viewHeight)
    {
        var stops = new List<ReadingStop>();
        AddDown(stops, new PageBox(0, 0, pageWidth, pageHeight), viewWidth / pageWidth, viewHeight);
        return stops;
    }

    private static void AddDown(List<ReadingStop> stops, PageBox box, double scale, double viewHeight)
    {
        double screen = viewHeight / scale;
        double step = Math.Max(screen - Overlap, screen * 0.5);
        double y = box.Y;
        stops.Add(new ReadingStop(box.X, y, scale));
        while (y + screen < box.Bottom - 0.5)
        {
            y = Math.Min(y + step, box.Bottom - screen); // the last stop ends at the foot of the block
            stops.Add(new ReadingStop(box.X, y, scale));
        }
    }

    /// <summary>
    /// Beta: vertical text, right to left. To start with, whole lines fit the window's height, so each step
    /// moves left by as many lines as fit. Zoomed in further (<paramref name="zoom"/> above 1), a line no
    /// longer fits, so each line is read down to its end before moving left to the next one.
    /// </summary>
    public static IReadOnlyList<ReadingStop> ForVertical(VerticalLayout layout, double pageWidth, double viewWidth, double viewHeight, double zoom)
    {
        var stops = new List<ReadingStop>();
        if (layout.Title is { } title)
            stops.Add(new ReadingStop(0, title.Y - Margin, viewWidth / pageWidth));

        foreach (var tier in layout.Tiers)
        {
            double top = tier.Box.Y - Margin, height = tier.Box.Height + 2 * Margin;
            double scale = Math.Min(viewHeight / height, MaxCharacterSize / layout.CharacterSize) * zoom;
            double across = viewWidth / scale, screen = viewHeight / scale;
            var lines = tier.Lines;

            if (screen >= height - 0.5)
            {
                for (int i = 0; i < lines.Count;)
                {
                    double right = lines[i].Right + Margin;
                    stops.Add(new ReadingStop(right - across, top, scale));
                    int next = i + 1;
                    while (next < lines.Count && lines[next].Left >= right - across)
                        next++;
                    i = next;
                }
                continue;
            }

            double overlap = Math.Min(1.5 * layout.CharacterSize, screen * 0.5);
            int screens = 1 + (int)Math.Ceiling((height - screen) / (screen - overlap) - 0.001);
            foreach (var line in lines)
                for (int k = 0; k < screens; k++)
                    stops.Add(new ReadingStop(line.Right + Margin - across, top + (height - screen) * k / (screens - 1), scale));
        }
        return stops;
    }
}
