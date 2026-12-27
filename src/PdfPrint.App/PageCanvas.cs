using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfPrint.Core.Logging;
using PdfPrint.Core.Pdf;
using PdfPrint.Core.Reading;

namespace PdfPrint.App;

/// <summary>
/// Draws the pages of a PDF at any zoom and position. Only the part of a page in or near the window is
/// rendered, in the background, so large zooms stay sharp without using much memory.
/// </summary>
public sealed class PageCanvas : FrameworkElement
{
    /// <summary>Window units per point at 100%.</summary>
    public const double ActualSize = 96.0 / 72.0;
    public const double MinScale = 0.1 * ActualSize, MaxScale = 10 * ActualSize;

    private static readonly Brush Backdrop = Frozen(Color.FromRgb(0xD8, 0xD8, 0xD8));
    private static readonly Pen PageEdge = FrozenPen(Color.FromRgb(0xAA, 0xAA, 0xAA));

    /// <summary>A rendered part of a page. All values are device pixels.</summary>
    private sealed record Part(BitmapSource Image, int PageWidth, int PageHeight, Int32Rect Area);

    private readonly record struct Need(int Page, int PageWidth, int PageHeight, Int32Rect Visible, Int32Rect Area);

    private readonly Dictionary<int, Part> _parts = [];
    private readonly HashSet<int> _broken = [];
    private PdfDocument? _pdf;
    private bool _rendering;

    public PageCanvas()
    {
        ClipToBounds = true;
        SnapsToDevicePixels = true;
    }

    public PageFlow Flow { get; private set; } = new([]);
    public double Scale { get; private set; } = ActualSize;
    public double OffsetX { get; private set; }
    public double OffsetY { get; private set; }
    public double MaxOffsetX => Math.Max(0, Flow.ContentWidth(Scale) - ActualWidth);
    public double MaxOffsetY => Math.Max(0, Flow.ContentHeight(Scale) - ActualHeight);

    /// <summary>Raised after the zoom or the position changes.</summary>
    public event EventHandler? ViewChanged;

    /// <summary>True once everything in the window is drawn at the right sharpness.</summary>
    public bool IsUpToDate => !_rendering && !Needs().Any(IsMissing);

    public void Show(PdfDocument pdf)
    {
        _pdf = pdf;
        _parts.Clear();
        _broken.Clear();
        Flow = new PageFlow(Enumerable.Range(0, pdf.PageCount).Select(pdf.PageSize));
        SetView(Scale, 0, 0);
    }

    public void Clear()
    {
        _pdf = null;
        _parts.Clear();
        Flow = new PageFlow([]);
        InvalidateVisual();
    }

    public PageBox BoxOf(int page, double scale) => Flow.PageAt(page, scale, ActualWidth);

    /// <summary>Moves to a zoom and position, kept inside the document.</summary>
    public void SetView(double scale, double x, double y)
    {
        Scale = Math.Clamp(scale, MinScale, MaxScale);
        OffsetX = Math.Clamp(x, 0, MaxOffsetX);
        OffsetY = Math.Clamp(y, 0, MaxOffsetY);
        InvalidateVisual();
        RenderMissing();
        ViewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Changes the zoom while keeping the point under <paramref name="at"/> where it is.</summary>
    public void ZoomTo(double scale, Point at)
    {
        if (Flow.Count == 0)
            return;
        scale = Math.Clamp(scale, MinScale, MaxScale);
        int page = Flow.IndexAt(OffsetY + at.Y, Scale);
        var before = BoxOf(page, Scale);
        double x = (OffsetX + at.X - before.X) / Scale, y = (OffsetY + at.Y - before.Y) / Scale;
        var after = BoxOf(page, scale);
        SetView(scale, after.X + x * scale - at.X, after.Y + y * scale - at.Y);
    }

    protected override Size MeasureOverride(Size available) => new(
        double.IsInfinity(available.Width) ? 0 : available.Width,
        double.IsInfinity(available.Height) ? 0 : available.Height);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Backdrop, null, new Rect(RenderSize));
        double dpi = Dpi;
        foreach (int page in PagesBetween(OffsetY, OffsetY + ActualHeight))
        {
            var box = BoxOf(page, Scale);
            // Start pages on whole device pixels, or the text turns soft.
            double left = Math.Round((box.X - OffsetX) * dpi) / dpi, top = Math.Round((box.Y - OffsetY) * dpi) / dpi;
            dc.DrawRectangle(Brushes.White, PageEdge, new Rect(left, top, box.Width, box.Height));
            if (!_parts.TryGetValue(page, out var part))
                continue;
            // While a sharper one is on its way, the old part is stretched to the new zoom.
            double sx = PixelSize(box.Width) / (double)part.PageWidth / dpi, sy = PixelSize(box.Height) / (double)part.PageHeight / dpi;
            dc.DrawImage(part.Image, new Rect(left + part.Area.X * sx, top + part.Area.Y * sy, part.Area.Width * sx, part.Area.Height * sy));
        }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        RenderMissing();
    }

    private double Dpi => VisualTreeHelper.GetDpi(this).DpiScaleX;

    private int PixelSize(double size) => Math.Max(1, (int)Math.Round(size * Dpi));

    private IEnumerable<int> PagesBetween(double top, double bottom)
    {
        if (Flow.Count == 0 || ActualWidth <= 0 || ActualHeight <= 0)
            yield break;
        for (int page = Flow.IndexAt(top, Scale); page < Flow.Count && BoxOf(page, Scale).Y < bottom; page++)
            if (BoxOf(page, Scale).Bottom > top)
                yield return page;
    }

    /// <summary>What should be rendered: the parts of pages in the window, and a little above and below.</summary>
    private List<Need> Needs()
    {
        double dpi = Dpi, extra = ActualHeight / 4;
        var needs = new List<Need>();
        foreach (int page in PagesBetween(OffsetY - extra, OffsetY + ActualHeight + extra))
        {
            var box = BoxOf(page, Scale);
            int width = PixelSize(box.Width), height = PixelSize(box.Height);
            Int32Rect Area(double above)
            {
                int x0 = Math.Clamp((int)Math.Floor((OffsetX - box.X) * dpi) - 1, 0, width);
                int x1 = Math.Clamp((int)Math.Ceiling((OffsetX + ActualWidth - box.X) * dpi) + 1, 0, width);
                int y0 = Math.Clamp((int)Math.Floor((OffsetY - above - box.Y) * dpi) - 1, 0, height);
                int y1 = Math.Clamp((int)Math.Ceiling((OffsetY + ActualHeight + above - box.Y) * dpi) + 1, 0, height);
                return new Int32Rect(x0, y0, Math.Max(0, x1 - x0), Math.Max(0, y1 - y0));
            }
            var area = Area(extra);
            if (area.Width > 0 && area.Height > 0)
                needs.Add(new Need(page, width, height, Area(0), area));
        }
        // What's in the window comes first.
        return needs.OrderByDescending(n => (long)n.Visible.Width * n.Visible.Height).ToList();
    }

    private bool IsMissing(Need need)
    {
        if (_broken.Contains(need.Page))
            return false;
        if (!_parts.TryGetValue(need.Page, out var part) || part.PageWidth != need.PageWidth || part.PageHeight != need.PageHeight)
            return true;
        var (have, want) = (part.Area, need.Visible);
        return want.Width > 0 && want.Height > 0 &&
               (want.X < have.X || want.Y < have.Y || want.X + want.Width > have.X + have.Width || want.Y + want.Height > have.Y + have.Height);
    }

    /// <summary>Renders one part at a time until the window is up to date, always for the newest position.</summary>
    private async void RenderMissing()
    {
        if (_rendering)
            return;
        _rendering = true;
        try
        {
            while (_pdf is { } pdf)
            {
                var needs = Needs();
                foreach (int page in _parts.Keys.Where(p => needs.All(n => n.Page != p)).ToList())
                    _parts.Remove(page);
                int next = needs.FindIndex(IsMissing);
                if (next < 0)
                    break;

                var need = needs[next];
                BitmapSource? image = null;
                try
                {
                    image = await Task.Run(() => Render(pdf, need));
                }
                catch (ObjectDisposedException)
                {
                    break; // the window was closed
                }
                catch (Exception ex) when (ex is PdfLoadException or OutOfMemoryException)
                {
                    Log.Error($"Couldn't draw page {need.Page + 1}", ex);
                    _broken.Add(need.Page);
                }

                if (image is not null && ReferenceEquals(pdf, _pdf))
                {
                    _parts[need.Page] = new Part(image, need.PageWidth, need.PageHeight, need.Area);
                    InvalidateVisual();
                }
            }
        }
        finally
        {
            _rendering = false;
        }
    }

    private static BitmapSource Render(PdfDocument pdf, Need need)
    {
        var a = need.Area;
        var image = pdf.RenderPart(need.Page, need.PageWidth, need.PageHeight, a.X, a.Y, a.Width, a.Height);
        var bitmap = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgr32, null, image.Pixels, image.Stride);
        bitmap.Freeze();
        return bitmap;
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Color color)
    {
        var pen = new Pen(Frozen(color), 1);
        pen.Freeze();
        return pen;
    }
}
