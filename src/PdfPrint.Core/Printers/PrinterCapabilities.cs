using System.Drawing.Printing;
using PdfPrint.Core.Logging;

namespace PdfPrint.Core.Printers;

public enum LayoutSupport
{
    Yes,

    /// <summary>The driver didn't say, or the question doesn't apply. The layout is allowed, with a note.</summary>
    Unsure,

    No,
}

/// <summary>Whether a printer can do a layout. The texts are null when there is nothing to say.</summary>
/// <param name="Short">A few words for the layout button, when the answer is no.</param>
/// <param name="Detail">The whole reason, as one or more sentences.</param>
public sealed record LayoutCheck(LayoutSupport Support, string? Short = null, string? Detail = null);

/// <summary>What Windows and the printer's driver say the printer can do.</summary>
public sealed class PrinterCapabilities
{
    public required string Name { get; init; }

    /// <summary>False when Windows has no such printer.</summary>
    public required bool IsValid { get; init; }

    /// <summary>Automatic double-sided printing; null when the driver didn't say.</summary>
    public bool? CanDuplex { get; init; }

    /// <summary>Whether the driver listed any paper sizes at all.</summary>
    public bool KnowsPaper { get; init; }

    public PaperSize? A4 { get; init; }
    public PaperSize? A3 { get; init; }

    /// <summary>Saves a file instead of using paper, e.g. Microsoft Print to PDF.</summary>
    public bool SavesToFile { get; init; }

    /// <summary>Asks Windows and the driver. Can take seconds for a network printer, so not for the UI thread.</summary>
    public static PrinterCapabilities Query(string printerName)
    {
        try
        {
            var ps = new PrinterSettings { PrinterName = printerName };
            if (!ps.IsValid)
                return new PrinterCapabilities { Name = printerName, IsValid = false };

            var sizes = ps.PaperSizes.Cast<PaperSize>().ToList();
            string? port = PrinterNative.Port(printerName);
            var caps = new PrinterCapabilities
            {
                Name = printerName,
                IsValid = true,
                // System.Drawing reports "the driver didn't answer" as false, so ask again to tell the two apart.
                CanDuplex = ps.CanDuplex ? true : PrinterNative.Duplex(printerName, port),
                KnowsPaper = sizes.Count > 0,
                A4 = FindPaper(sizes, PaperKind.A4, rawKind: 9, "A4"),
                A3 = FindPaper(sizes, PaperKind.A3, rawKind: 8, "A3"),
                SavesToFile = IsFilePort(port),
            };
            Log.Info($"Printer '{printerName}': duplex={caps.CanDuplex?.ToString() ?? "?"} sizes={sizes.Count} " +
                     $"A4={caps.A4 is not null} A3={caps.A3 is not null} file={caps.SavesToFile}");
            return caps;
        }
        catch (Exception ex)
        {
            Log.Warn($"Couldn't read what '{printerName}' can do: {ex.Message}");
            return Unknown(printerName);
        }
    }

    /// <summary>For a driver that fails or doesn't answer in time.</summary>
    public static PrinterCapabilities Unknown(string printerName) => new() { Name = printerName, IsValid = true };

    internal static bool IsFilePort(string? port) =>
        port is not null && (port.Equals("PORTPROMPT:", StringComparison.OrdinalIgnoreCase) || port.Equals("FILE:", StringComparison.OrdinalIgnoreCase));

    /// <summary>Select by kind, then raw kind, then name. Never by index.</summary>
    internal static PaperSize? FindPaper(IReadOnlyList<PaperSize> sizes, PaperKind kind, int rawKind, string name) =>
        sizes.FirstOrDefault(p => p.Kind == kind)
        ?? sizes.FirstOrDefault(p => p.RawKind == rawKind)
        ?? sizes.FirstOrDefault(p => p.PaperName.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase)
                                     || p.PaperName.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The paper for a layout; the standard Windows size if the driver listed none. Null if it isn't offered.</summary>
    public PaperSize? PaperFor(PrintMode mode)
    {
        bool a3 = mode == PrintMode.BookletA3;
        var size = a3 ? A3 : A4;
        if (size is null && !KnowsPaper)
            size = a3 ? new PaperSize("A3", 1169, 1654) { RawKind = (int)PaperKind.A3 } : new PaperSize("A4", 827, 1169) { RawKind = (int)PaperKind.A4 };
        return size;
    }

    public LayoutCheck Check(PrintMode mode)
    {
        if (!IsValid)
            return new(LayoutSupport.No, "Printer not found", $"The printer '{Name}' can't be found.");

        string paper = mode.Paper();
        if (PaperFor(mode) is null)
            return new(LayoutSupport.No, $"No {paper} paper", $"Windows says '{Name}' doesn't take {paper} paper.");

        if (mode.IsDoubleSided() && CanDuplex == false && !SavesToFile)
            return new(LayoutSupport.No, "No double-sided printing",
                $"Windows says '{Name}' can't print double-sided. If it can, check that its duplex unit is switched on in the printer's properties in Windows.");

        if (mode.IsDoubleSided() && SavesToFile)
            return new(LayoutSupport.Unsure, null,
                $"'{Name}' saves a file. To print that file later, choose double-sided, flipped on the {(mode.IsBooklet() ? "short" : "long")} edge.");

        bool unsurePaper = !KnowsPaper, unsureDuplex = mode.IsDoubleSided() && CanDuplex is null;
        if (unsurePaper || unsureDuplex)
        {
            string what = (unsurePaper, unsureDuplex) switch
            {
                (true, true) => $"takes {paper} paper or prints double-sided",
                (true, false) => $"takes {paper} paper",
                _ => "prints double-sided",
            };
            return new(LayoutSupport.Unsure, null, $"'{Name}' didn't say whether it {what}. Try a short PDF first.");
        }

        return new(LayoutSupport.Yes);
    }

    /// <summary>
    /// The layout to select on this printer: the one wanted if it's allowed, otherwise the nearest simpler one.
    /// Null if there's none, in which case the user has to choose.
    /// </summary>
    public PrintMode? Nearest(PrintMode wanted)
    {
        PrintMode[] order = wanted switch
        {
            PrintMode.BookletA3 => [PrintMode.BookletA3, PrintMode.BookletA4, PrintMode.DuplexA4, PrintMode.SingleA4],
            PrintMode.BookletA4 => [PrintMode.BookletA4, PrintMode.DuplexA4, PrintMode.SingleA4],
            PrintMode.DuplexA4 => [PrintMode.DuplexA4, PrintMode.SingleA4],
            _ => [wanted],
        };
        foreach (var mode in order)
        {
            if (Check(mode).Support != LayoutSupport.No)
                return mode;
        }
        return null;
    }
}

public static class PrinterDiscovery
{
    public const string PreferredPrinterHint = "OKI C811";

    public static IReadOnlyList<string> InstalledPrinters() =>
        PrinterSettings.InstalledPrinters.Cast<string>().ToList();

    /// <summary>The Windows default printer, or null if there is none.</summary>
    public static string? DefaultPrinter()
    {
        var def = new PrinterSettings();
        return def.IsValid ? def.PrinterName : null;
    }

    /// <summary>Last used (if still installed), else the first OKI C811, else the Windows default.</summary>
    public static string? ChoosePrinter(string? lastUsed) => ChoosePrinter(lastUsed, InstalledPrinters(), DefaultPrinter());

    public static string? ChoosePrinter(string? lastUsed, IReadOnlyList<string> installed, string? windowsDefault)
    {
        if (lastUsed is not null && installed.Contains(lastUsed, StringComparer.OrdinalIgnoreCase))
            return lastUsed;

        return installed.FirstOrDefault(p => p.Contains(PreferredPrinterHint, StringComparison.OrdinalIgnoreCase))
            ?? windowsDefault
            ?? installed.FirstOrDefault();
    }
}
