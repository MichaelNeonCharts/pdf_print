namespace PdfPrint.Core.Imposition;

public enum BookletSide { Front, Back }

/// <summary>
/// One side of a booklet sheet. Page numbers are 1-based positions in the booklet;
/// <c>null</c> means a blank (padding) page.
/// </summary>
public readonly record struct BookletSideLayout(int Sheet, BookletSide Side, int? Left, int? Right);

/// <summary>
/// Saddle-stitch page ordering. See docs/booklet-imposition.md.
/// </summary>
public static class BookletImposer
{
    /// <summary>Page count padded up to a multiple of 4.</summary>
    public static int PaddedCount(int pageCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageCount);
        return (pageCount + 3) / 4 * 4;
    }

    public static int SheetCount(int pageCount) => PaddedCount(pageCount) / 4;

    /// <summary>
    /// Returns sides in print order: sheet 1 front, sheet 1 back, sheet 2 front, ...
    /// </summary>
    public static IReadOnlyList<BookletSideLayout> Impose(int pageCount)
    {
        int n = PaddedCount(pageCount);
        int sheets = n / 4;
        var result = new List<BookletSideLayout>(sheets * 2);

        for (int s = 0; s < sheets; s++)
        {
            result.Add(new BookletSideLayout(s + 1, BookletSide.Front, Real(n - 2 * s), Real(2 * s + 1)));
            result.Add(new BookletSideLayout(s + 1, BookletSide.Back, Real(2 * s + 2), Real(n - 2 * s - 1)));
        }

        return result;

        int? Real(int page) => page <= pageCount ? page : null;
    }
}
