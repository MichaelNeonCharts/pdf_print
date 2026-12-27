namespace PdfPrint.Core.Reading;

/// <summary>
/// Pages one under another, centred, with a gap between them. Turns page positions (points) into positions
/// in the scrolled document (window units) and back.
/// </summary>
public sealed class PageFlow
{
    /// <summary>Space above, below and between pages, in window units. It doesn't grow with the zoom.</summary>
    public const double Gap = 12;

    private readonly (double Width, double Height)[] _sizes;
    private readonly double[] _above; // total height of the pages before each one, in points

    public PageFlow(IEnumerable<(double Width, double Height)> sizes)
    {
        _sizes = sizes.ToArray();
        _above = new double[_sizes.Length + 1];
        for (int i = 0; i < _sizes.Length; i++)
            _above[i + 1] = _above[i] + _sizes[i].Height;
        WidestPage = _sizes.Length == 0 ? 0 : _sizes.Max(s => s.Width);
    }

    public int Count => _sizes.Length;
    public double WidestPage { get; }
    public (double Width, double Height) SizeOf(int page) => _sizes[page];

    public double ContentWidth(double scale) => WidestPage * scale;
    public double ContentHeight(double scale) => _above[^1] * scale + Gap * (Count + 1);

    public PageBox PageAt(int page, double scale, double viewWidth)
    {
        double width = _sizes[page].Width * scale;
        return new PageBox((Math.Max(ContentWidth(scale), viewWidth) - width) / 2, _above[page] * scale + Gap * (page + 1),
            width, _sizes[page].Height * scale);
    }

    /// <summary>The page at a height in the scrolled document; a gap belongs to the page above it.</summary>
    public int IndexAt(double y, double scale)
    {
        int low = 0, high = Count - 1;
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            if (_above[mid] * scale + Gap * (mid + 1) <= y)
                low = mid;
            else
                high = mid - 1;
        }
        return low;
    }
}
