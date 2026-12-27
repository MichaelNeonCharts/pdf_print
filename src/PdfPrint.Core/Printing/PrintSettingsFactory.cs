using System.Drawing.Printing;
using PdfPrint.Core.Printers;

namespace PdfPrint.Core.Printing;

/// <summary>
/// The single place that maps a <see cref="PrintMode"/> to driver settings.
/// </summary>
public static class PrintSettingsFactory
{
    /// <summary>
    /// DEVMODE duplex values are relative to the paper, not the orientation:
    /// Vertical = DMDUP_VERTICAL = long-edge binding; Horizontal = DMDUP_HORIZONTAL = short-edge binding.
    /// </summary>
    public static Duplex DuplexFor(PrintMode mode) => mode switch
    {
        PrintMode.SingleA4 => Duplex.Simplex,
        PrintMode.DuplexA4 => Duplex.Vertical,
        PrintMode.BookletA3 or PrintMode.BookletA4 => Duplex.Horizontal,
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    public static bool IsLandscape(PrintMode mode) => mode.IsBooklet();

    public static int SlotsPerSide(PrintMode mode) => mode.IsBooklet() ? 2 : 1;

    public static PrinterSettings Create(PrintRequest request, PrinterCapabilities caps, string? paperSourceName)
    {
        var ps = new PrinterSettings
        {
            PrinterName = request.PrinterName,
            Collate = true,
        };
        ps.Copies = (short)Math.Clamp(request.Copies, 1, Math.Max((int)ps.MaximumCopies, 1));
        ps.Duplex = caps.CanDuplex == false ? Duplex.Simplex : DuplexFor(request.Mode); // "not known" is worth a try

        if (request.OutputFile is not null)
        {
            ps.PrintToFile = true;
            ps.PrintFileName = request.OutputFile;
        }

        var page = ps.DefaultPageSettings;
        page.PaperSize = caps.PaperFor(request.Mode)
                         ?? throw new PrintException("The printer doesn't offer the paper size this mode needs.");
        page.Landscape = IsLandscape(request.Mode);
        page.Color = !request.Greyscale;

        if (!string.IsNullOrWhiteSpace(paperSourceName))
        {
            var source = ps.PaperSources.Cast<PaperSource>()
                .FirstOrDefault(s => s.SourceName.Equals(paperSourceName, StringComparison.OrdinalIgnoreCase));
            if (source is not null)
                page.PaperSource = source;
            else
                Logging.Log.Warn($"Paper source '{paperSourceName}' not found on '{request.PrinterName}'; using the default.");
        }

        return ps;
    }
}
