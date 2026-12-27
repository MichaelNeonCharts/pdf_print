namespace PdfPrint.Core.Imposition;

/// <summary>
/// One printed side of a sheet. <see cref="Slots"/> holds zero-based source page indices
/// (left to right), or <c>null</c> for a blank slot.
/// </summary>
public sealed record SheetSide(IReadOnlyList<int?> Slots, bool IsBack);

public static class PrintPlanner
{
    /// <summary>
    /// Builds the ordered list of printed sides for a mode.
    /// </summary>
    /// <param name="pages">Zero-based source page indices to print, in reading order.</param>
    public static IReadOnlyList<SheetSide> Plan(PrintMode mode, IReadOnlyList<int> pages)
    {
        if (pages.Count == 0)
            throw new ArgumentException("There are no pages to print.", nameof(pages));

        return mode switch
        {
            PrintMode.SingleA4 => pages.Select(p => new SheetSide([p], IsBack: false)).ToList(),
            PrintMode.DuplexA4 => pages.Select((p, i) => new SheetSide([p], IsBack: i % 2 == 1)).ToList(),
            PrintMode.BookletA3 or PrintMode.BookletA4 => PlanBooklet(pages),
            _ => throw new ArgumentOutOfRangeException(nameof(mode)),
        };
    }

    private static List<SheetSide> PlanBooklet(IReadOnlyList<int> pages)
    {
        var order = BookletImposer.Impose(pages.Count);
        return order
            .Select(s => new SheetSide(
                [Map(s.Left), Map(s.Right)],
                IsBack: s.Side == BookletSide.Back))
            .ToList();

        int? Map(int? oneBased) => oneBased is { } n ? pages[n - 1] : null;
    }
}
