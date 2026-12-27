using System.Drawing.Printing;
using PdfPrint.Core.Imposition;
using PdfPrint.Core.Logging;
using PdfPrint.Core.PageRanges;
using PdfPrint.Core.Pdf;
using PdfPrint.Core.Printers;
using PdfPrint.Core.Settings;

namespace PdfPrint.Core.Printing;

public static class PdfPrinter
{
    /// <summary>
    /// Prints a PDF synchronously. Safe to call from a background thread.
    /// </summary>
    /// <exception cref="PrintException">Anything the user needs to know about, with a readable message.</exception>
    public static PrintResult Print(PrintRequest request, AppSettings settings,
        IProgress<PrintProgress>? progress = null, CancellationToken cancel = default) =>
        Print(request, settings, PrinterCapabilities.Query(request.PrinterName), progress, cancel);

    internal static PrintResult Print(PrintRequest request, AppSettings settings, PrinterCapabilities caps,
        IProgress<PrintProgress>? progress = null, CancellationToken cancel = default)
    {
        Log.Info($"Print {request.Mode} '{request.FilePath}' -> '{request.PrinterName}' copies={request.Copies} " +
                 $"pages='{request.PageRange}' grey={request.Greyscale} actual={request.ActualSize} render={settings.RenderMethod}");

        if (!File.Exists(request.FilePath))
            throw new PrintException($"Can't find '{request.FilePath}'.");

        var check = caps.Check(request.Mode);
        if (check.Support == LayoutSupport.No)
            throw new PrintException($"{check.Detail} Nothing was printed.");
        IReadOnlyList<string> warnings = check.Detail is { } note ? [note] : [];

        PdfDocument pdf;
        try
        {
            pdf = PdfDocument.Open(request.FilePath, request.OwnerPassword);
        }
        catch (PdfLoadException ex)
        {
            throw new PrintException(ex.Message, ex);
        }

        using (pdf)
        {
            if (!pdf.CanPrint)
                throw new PrintException($"'{Path.GetFileName(request.FilePath)}' doesn't allow printing. Open it in PDF View/Print to view it, or to enter the owner password.");
            if (pdf.PageCount == 0)
                throw new PrintException($"'{Path.GetFileName(request.FilePath)}' has no pages.");

            IReadOnlyList<int> pages;
            try
            {
                pages = PageRange.Parse(request.PageRange, pdf.PageCount);
            }
            catch (FormatException ex)
            {
                throw new PrintException($"Page range: {ex.Message}", ex);
            }

            var sides = PrintPlanner.Plan(request.Mode, pages);
            settings.PaperSource.TryGetValue(request.Mode, out var source);

            using var doc = new SheetPrintDocument(pdf, sides, request, settings, progress, cancel)
            {
                PrinterSettings = PrintSettingsFactory.Create(request, caps, source),
                PrintController = new StandardPrintController(),
                DocumentName = $"{Path.GetFileName(request.FilePath)} ({request.Mode.DisplayName()})",
                OriginAtMargins = false,
            };
            doc.DefaultPageSettings = doc.PrinterSettings.DefaultPageSettings;

            try
            {
                doc.Print();
            }
            catch (Exception ex) when (ex is not PrintException)
            {
                Log.Error("Printing failed", ex);
                throw new PrintException($"Printing failed: {ex.Message}", ex);
            }

            cancel.ThrowIfCancellationRequested();

            int sheets = SheetCounter.Sheets(request.Mode, pages.Count);
            Log.Info($"Spooled {sides.Count} sides ({sheets} sheets) for '{request.FilePath}'");
            return new PrintResult(sides.Count, sheets, warnings);
        }
    }
}
