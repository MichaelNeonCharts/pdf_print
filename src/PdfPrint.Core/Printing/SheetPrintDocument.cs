using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Printing;
using System.Runtime.InteropServices;
using PdfPrint.Core.Imposition;
using PdfPrint.Core.Layout;
using PdfPrint.Core.Pdf;
using PdfPrint.Core.Settings;

namespace PdfPrint.Core.Printing;

/// <summary>
/// Prints a list of <see cref="SheetSide"/>s, rendering each source page with PDFium into its slot.
/// Page settings are set once for the whole job; changing them per page breaks duplex pairing
/// on many drivers.
/// </summary>
internal sealed class SheetPrintDocument : PrintDocument
{
    private readonly PdfDocument _pdf;
    private readonly IReadOnlyList<SheetSide> _sides;
    private readonly int _slotsPerSide;
    private readonly PrintRequest _request;
    private readonly AppSettings _settings;
    private readonly IProgress<PrintProgress>? _progress;
    private readonly CancellationToken _cancel;
    private int _next;

    public SheetPrintDocument(PdfDocument pdf, IReadOnlyList<SheetSide> sides, PrintRequest request,
        AppSettings settings, IProgress<PrintProgress>? progress, CancellationToken cancel)
    {
        _pdf = pdf;
        _sides = sides;
        _slotsPerSide = PrintSettingsFactory.SlotsPerSide(request.Mode);
        _request = request;
        _settings = settings;
        _progress = progress;
        _cancel = cancel;
    }

    protected override void OnBeginPrint(PrintEventArgs e)
    {
        _next = 0;
        base.OnBeginPrint(e);
    }

    protected override void OnPrintPage(PrintPageEventArgs e)
    {
        if (_cancel.IsCancellationRequested)
        {
            e.Cancel = true;
            return;
        }

        var side = _sides[_next];
        _progress?.Report(new PrintProgress(_next, _sides.Count, $"Sending side {_next + 1} of {_sides.Count}…"));

        Graphics g = e.Graphics!;
        IntPtr hdc = g.GetHdc();
        DeviceGeometry geo;
        List<(int Page, Placement Place)> placements;
        try
        {
            geo = Gdi.Geometry(hdc);
            placements = PlaceSide(side, geo);

            if (_settings.RenderMethod == RenderMethod.Vector)
            {
                foreach (var (page, place) in placements)
                {
                    var r = DeviceRect(place.Target, geo);
                    _pdf.RenderToDc(page, hdc, r.X, r.Y, r.Width, r.Height, place.Rotation, _request.Greyscale);
                }
            }
        }
        finally
        {
            g.ReleaseHdc(hdc);
        }

        if (_settings.RenderMethod == RenderMethod.Bitmap)
        {
            g.PageUnit = GraphicsUnit.Pixel;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            foreach (var (page, place) in placements)
                DrawBitmap(g, page, place, geo);
        }

        _next++;
        e.HasMorePages = _next < _sides.Count;
    }

    private List<(int, Placement)> PlaceSide(SheetSide side, DeviceGeometry geo)
    {
        var slots = PageLayout.Slots(geo, _slotsPerSide);
        bool turn = side.IsBack && _request.Mode.IsBooklet() && _settings.BookletFlipBackSides;
        var result = new List<(int, Placement)>();

        for (int i = 0; i < side.Slots.Count; i++)
        {
            if (side.Slots[i] is not { } page)
                continue;
            var (w, h) = _pdf.PageSize(page);
            // An A4 page at 100% would run over its neighbour on an A4 booklet sheet, so there
            // "actual size" only applies to pages that fit in half a sheet.
            bool actual = _request.ActualSize &&
                          (_request.Mode != PrintMode.BookletA4 || PageLayout.FitsSlotAtFullSize(w, h, geo, _slotsPerSide));
            var place = PageLayout.Fit(w, h, slots[i], geo.DpiX, geo.DpiY, actual);
            if (turn)
                place = PageLayout.Rotate180(place, geo.PhysicalWidth, geo.PhysicalHeight);
            result.Add((page, place));
        }
        return result;
    }

    /// <summary>The DC origin is the top-left of the printable area, not of the paper.</summary>
    private static Rectangle DeviceRect(Layout.Rect r, DeviceGeometry geo) => new(
        (int)Math.Round(r.X - geo.PrintableX),
        (int)Math.Round(r.Y - geo.PrintableY),
        Math.Max(1, (int)Math.Round(r.Width)),
        Math.Max(1, (int)Math.Round(r.Height)));

    private void DrawBitmap(Graphics g, int page, Placement place, DeviceGeometry geo)
    {
        var dest = DeviceRect(place.Target, geo);
        double factor = Math.Min(1.0, _settings.BitmapDpi / Math.Max(geo.DpiX, geo.DpiY));
        int w = Math.Max(1, (int)Math.Round(dest.Width * factor));
        int h = Math.Max(1, (int)Math.Round(dest.Height * factor));

        var img = _pdf.RenderToImage(page, w, h, place.Rotation, _request.Greyscale, forPrinting: true);
        var handle = GCHandle.Alloc(img.Pixels, GCHandleType.Pinned);
        try
        {
            using var bmp = new Bitmap(img.Width, img.Height, img.Stride, PixelFormat.Format32bppArgb, handle.AddrOfPinnedObject());
            g.DrawImage(bmp, dest);
        }
        finally
        {
            handle.Free();
        }
    }
}

internal static class Gdi
{
    private const int HORZRES = 8, VERTRES = 10, LOGPIXELSX = 88, LOGPIXELSY = 90;
    private const int PHYSICALWIDTH = 110, PHYSICALHEIGHT = 111, PHYSICALOFFSETX = 112, PHYSICALOFFSETY = 113;

    [DllImport("gdi32.dll")]
    private static extern int GetDeviceCaps(IntPtr hdc, int index);

    public static DeviceGeometry Geometry(IntPtr hdc) => new(
        DpiX: GetDeviceCaps(hdc, LOGPIXELSX),
        DpiY: GetDeviceCaps(hdc, LOGPIXELSY),
        PhysicalWidth: GetDeviceCaps(hdc, PHYSICALWIDTH),
        PhysicalHeight: GetDeviceCaps(hdc, PHYSICALHEIGHT),
        PrintableX: GetDeviceCaps(hdc, PHYSICALOFFSETX),
        PrintableY: GetDeviceCaps(hdc, PHYSICALOFFSETY),
        PrintableWidth: GetDeviceCaps(hdc, HORZRES),
        PrintableHeight: GetDeviceCaps(hdc, VERTRES));
}
