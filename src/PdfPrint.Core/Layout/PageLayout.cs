namespace PdfPrint.Core.Layout;

public readonly record struct Rect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
}

/// <summary>Where a source page lands on the sheet, in device pixels, and how it is rotated.</summary>
/// <param name="Rotation">Quarter turns clockwise (0-3), as PDFium expects.</param>
public readonly record struct Placement(Rect Target, int Rotation);

/// <summary>Geometry of the printed side in device pixels (as reported by the driver).</summary>
public readonly record struct DeviceGeometry(
    double DpiX, double DpiY,
    double PhysicalWidth, double PhysicalHeight,
    double PrintableX, double PrintableY,
    double PrintableWidth, double PrintableHeight)
{
    /// <summary>Largest hard margin on the left/right edges.</summary>
    public double MarginX => Math.Max(PrintableX, PhysicalWidth - PrintableX - PrintableWidth);

    /// <summary>Largest hard margin on the top/bottom edges.</summary>
    public double MarginY => Math.Max(PrintableY, PhysicalHeight - PrintableY - PrintableHeight);
}

public static class PageLayout
{
    /// <summary>
    /// Splits the physical page into <paramref name="slotCount"/> side-by-side slots, each inset by
    /// the printer's hard margin on every side so nothing is clipped and fronts and backs line up.
    /// </summary>
    public static IReadOnlyList<Rect> Slots(DeviceGeometry g, int slotCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(slotCount);
        double slotWidth = g.PhysicalWidth / slotCount;
        var slots = new List<Rect>(slotCount);
        for (int i = 0; i < slotCount; i++)
        {
            slots.Add(new Rect(
                i * slotWidth + g.MarginX,
                g.MarginY,
                Math.Max(1, slotWidth - 2 * g.MarginX),
                Math.Max(1, g.PhysicalHeight - 2 * g.MarginY)));
        }
        return slots;
    }

    /// <summary>
    /// Fits a source page (size in PDF points, already allowing for /Rotate) into a slot.
    /// When the page and slot orientations differ, rotates 90° anticlockwise (top of the page
    /// to the left edge), matching how Windows and Acrobat print landscape on portrait paper.
    /// </summary>
    /// <param name="actualSize">Print at 100% (centred) instead of scaling to fit.</param>
    public static Placement Fit(double pageWidthPt, double pageHeightPt, Rect slot, double dpiX, double dpiY, bool actualSize)
    {
        if (pageWidthPt <= 0 || pageHeightPt <= 0)
            throw new ArgumentException("Page size must be positive.");

        bool pageLandscape = pageWidthPt > pageHeightPt;
        bool slotLandscape = slot.Width > slot.Height;
        bool turned = pageLandscape != slotLandscape;
        int rotation = turned ? 3 : 0;

        // Size of the (possibly rotated) page in inches.
        double wIn = (turned ? pageHeightPt : pageWidthPt) / 72.0;
        double hIn = (turned ? pageWidthPt : pageHeightPt) / 72.0;

        double slotWIn = slot.Width / dpiX;
        double slotHIn = slot.Height / dpiY;

        double scale = actualSize ? 1.0 : Math.Min(slotWIn / wIn, slotHIn / hIn);

        double targetW = wIn * scale * dpiX;
        double targetH = hIn * scale * dpiY;
        double x = slot.X + (slot.Width - targetW) / 2;
        double y = slot.Y + (slot.Height - targetH) / 2;

        return new Placement(new Rect(x, y, targetW, targetH), rotation);
    }

    /// <summary>
    /// Whether a page fits its share of the paper (hard margins ignored) at 100%, allowing 1% for rounding.
    /// </summary>
    public static bool FitsSlotAtFullSize(double pageWidthPt, double pageHeightPt, DeviceGeometry g, int slotCount)
    {
        double slotW = g.PhysicalWidth / slotCount / g.DpiX * 72, slotH = g.PhysicalHeight / g.DpiY * 72;
        const double tolerance = 1.01;
        return Math.Min(pageWidthPt, pageHeightPt) <= Math.Min(slotW, slotH) * tolerance
            && Math.Max(pageWidthPt, pageHeightPt) <= Math.Max(slotW, slotH) * tolerance;
    }

    /// <summary>
    /// Mirrors a placement for a sheet side that is turned 180° (used when a printer flips
    /// duplex backs the opposite way to what we expect).
    /// </summary>
    public static Placement Rotate180(Placement p, double physicalWidth, double physicalHeight) =>
        new(new Rect(physicalWidth - p.Target.Right, physicalHeight - p.Target.Bottom, p.Target.Width, p.Target.Height),
            (p.Rotation + 2) % 4);
}
