using System.Collections.Concurrent;
using PdfPrint.Core.Pdf;

namespace PdfPrint.Core.Reading;

public enum ReadingMode
{
    /// <summary>Ordinary scrolling.</summary>
    Off,

    /// <summary>Page Down follows the text columns.</summary>
    Columns,

    /// <summary>Beta: Page Down follows vertical Japanese from right to left.</summary>
    Vertical,
}

/// <param name="Found">False when the page is shown at full width because nothing suitable was found on it.</param>
public sealed record PageReading(IReadOnlyList<ReadingStop> Stops, bool Found);

/// <summary>Looks at pages when they're needed and remembers what it found. Safe to call from any thread.</summary>
public sealed class PageAnalyser(PdfDocument pdf)
{
    private readonly ConcurrentDictionary<(int Page, int Columns), IReadOnlyList<ReadingBlock>> _blocks = new();
    private readonly ConcurrentDictionary<int, bool> _spreads = new();
    private readonly ConcurrentDictionary<int, (TextDirection Direction, VerticalLayout? Layout)> _vertical = new();

    /// <param name="columns">0 to find the columns, or the number that the user chose.</param>
    public IReadOnlyList<ReadingBlock> Blocks(int page, int columns = 0) => _blocks.GetOrAdd((page, columns), key =>
    {
        var ink = Ink(key.Page, contrast: 45, halve: true);
        if (key.Columns != 0)
            return ColumnFinder.SplitEvenly(ink, key.Columns);

        var blocks = ColumnFinder.Find(ink);
        // A page of diagrams or tables in a scanned book doesn't show by itself that it's a spread.
        if (!blocks.Any(b => b.IsColumn) && SpreadFinder.HasGutter(ink.WithoutSpecks()) && NeighboursAreSpreads(key.Page))
            blocks = ColumnFinder.Find(ink, likeNeighbours: true);
        return blocks;
    });

    private bool NeighboursAreSpreads(int page)
    {
        int[] near = [.. new[] { page - 1, page + 1, page - 2, page + 2 }.Where(p => p >= 0 && p < pdf.PageCount)];
        return near.Length > 0 && near.Count(IsSpread) >= Math.Min(2, near.Length);
    }

    private bool IsSpread(int page) => _spreads.GetOrAdd(page, p =>
        SpreadFinder.Find(Ink(p, contrast: 45, halve: true).WithoutSpecks(), likeNeighbours: false) is not null);

    /// <summary>The upright lines on a page, or no layout when it isn't clearly vertical text.</summary>
    public (TextDirection Direction, VerticalLayout? Layout) Vertical(int page) => _vertical.GetOrAdd(page, p =>
    {
        var ink = Ink(p, contrast: 70, halve: false);
        var direction = VerticalTextFinder.Direction(pdf.CharacterDirections(p), ink);
        return (direction, direction == TextDirection.Vertical ? VerticalTextFinder.Layout(ink) : null);
    });

    /// <summary>The Page Down positions for a page in a window of the given size.</summary>
    /// <param name="zoom">Only used for vertical text: above 1 is larger than whole lines fitted to the window.</param>
    public PageReading Read(int page, ReadingMode mode, int columns, double viewWidth, double viewHeight, double zoom)
    {
        var (width, height) = pdf.PageSize(page);
        if (mode == ReadingMode.Vertical)
        {
            if (Vertical(page).Layout is { } layout)
                return new PageReading(ReadingStops.ForVertical(layout, width, viewWidth, viewHeight, zoom), true);
        }
        else
        {
            var blocks = Blocks(page, columns);
            if (blocks.Any(b => b.IsColumn))
                return new PageReading(ReadingStops.ForBlocks(blocks, width, height, viewWidth, viewHeight), true);
        }
        return new PageReading(ReadingStops.ForWholePage(width, height, viewWidth, viewHeight), false);
    }

    private PageInk Ink(int page, int contrast, bool halve)
    {
        var (width, height) = pdf.PageSize(page);
        double scale = PageInk.AnalysisScale(width, height);
        var image = pdf.RenderToImage(page, Math.Max(2, (int)Math.Round(width * scale)), Math.Max(2, (int)Math.Round(height * scale)),
            rotation: 0, greyscale: false, forPrinting: false);
        return PageInk.FromImage(image, scale, contrast, halve);
    }
}
