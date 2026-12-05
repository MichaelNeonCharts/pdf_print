namespace PdfPrint.Core.PageRanges;

public static class PageRange
{
    /// <summary>
    /// Parses a range like "1-4, 7, 10-" into zero-based page indices, in the order given.
    /// Empty or null means all pages.
    /// </summary>
    /// <exception cref="FormatException">The range is malformed or outside the document.</exception>
    public static IReadOnlyList<int> Parse(string? range, int pageCount)
    {
        if (string.IsNullOrWhiteSpace(range))
            return Enumerable.Range(0, pageCount).ToList();

        var result = new List<int>();
        foreach (var raw in range.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            int dash = raw.IndexOf('-');
            int from, to;
            if (dash < 0)
            {
                from = to = ParseNumber(raw, raw);
            }
            else
            {
                string a = raw[..dash].Trim(), b = raw[(dash + 1)..].Trim();
                from = a.Length == 0 ? 1 : ParseNumber(a, raw);
                to = b.Length == 0 ? pageCount : ParseNumber(b, raw);
            }

            if (from > to)
                throw new FormatException($"'{raw}' runs backwards.");
            if (to > pageCount)
                throw new FormatException($"'{raw}' goes past the last page ({pageCount}).");

            for (int p = from; p <= to; p++)
                result.Add(p - 1);
        }

        if (result.Count == 0)
            throw new FormatException("The page range doesn't include any pages.");
        return result;
    }

    private static int ParseNumber(string s, string part)
    {
        if (!int.TryParse(s, out int n) || n < 1)
            throw new FormatException($"'{part}' isn't a valid page number or range.");
        return n;
    }
}
