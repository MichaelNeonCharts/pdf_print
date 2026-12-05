using System.Drawing.Printing;

namespace PdfPrint.Core.Printers;

public sealed record CapabilityIssue(string Message, bool IsBlocking);

public sealed class PrinterCapabilities
{
    public required string Name { get; init; }
    public required bool IsValid { get; init; }
    public required bool CanDuplex { get; init; }
    public PaperSize? A4 { get; init; }
    public PaperSize? A3 { get; init; }
    public required IReadOnlyList<string> PaperSources { get; init; }

    public static PrinterCapabilities Query(string printerName)
    {
        var ps = new PrinterSettings { PrinterName = printerName };
        if (!ps.IsValid)
        {
            return new PrinterCapabilities { Name = printerName, IsValid = false, CanDuplex = false, PaperSources = [] };
        }

        var sizes = ps.PaperSizes.Cast<PaperSize>().ToList();
        return new PrinterCapabilities
        {
            Name = printerName,
            IsValid = true,
            CanDuplex = ps.CanDuplex,
            A4 = FindPaper(sizes, PaperKind.A4, rawKind: 9, "A4"),
            A3 = FindPaper(sizes, PaperKind.A3, rawKind: 8, "A3"),
            PaperSources = ps.PaperSources.Cast<PaperSource>().Select(s => s.SourceName).ToList(),
        };
    }

    /// <summary>Select by kind, then raw kind, then name. Never by index.</summary>
    internal static PaperSize? FindPaper(IReadOnlyList<PaperSize> sizes, PaperKind kind, int rawKind, string name) =>
        sizes.FirstOrDefault(p => p.Kind == kind)
        ?? sizes.FirstOrDefault(p => p.RawKind == rawKind)
        ?? sizes.FirstOrDefault(p => p.PaperName.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase)
                                     || p.PaperName.Equals(name, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<CapabilityIssue> CheckFor(PrintMode mode)
    {
        var issues = new List<CapabilityIssue>();
        if (!IsValid)
        {
            issues.Add(new($"The printer '{Name}' can't be found.", true));
            return issues;
        }

        if (mode == PrintMode.BookletA3 && A3 is null)
            issues.Add(new($"'{Name}' doesn't offer A3 paper, which booklet mode needs.", true));
        if (mode != PrintMode.BookletA3 && A4 is null)
            issues.Add(new($"'{Name}' doesn't offer A4 paper.", true));
        if (mode != PrintMode.SingleA4 && !CanDuplex)
            issues.Add(new($"'{Name}' can't print double-sided.", false));

        return issues;
    }
}

public static class PrinterDiscovery
{
    public const string PreferredPrinterHint = "OKI C811";

    public static IReadOnlyList<string> InstalledPrinters() =>
        PrinterSettings.InstalledPrinters.Cast<string>().ToList();

    /// <summary>Last used (if still installed), else the first OKI C811, else the Windows default.</summary>
    public static string? ChoosePrinter(string? lastUsed)
    {
        var installed = InstalledPrinters();
        if (lastUsed is not null && installed.Contains(lastUsed, StringComparer.OrdinalIgnoreCase))
            return lastUsed;

        var oki = installed.FirstOrDefault(p => p.Contains(PreferredPrinterHint, StringComparison.OrdinalIgnoreCase));
        if (oki is not null)
            return oki;

        var def = new PrinterSettings();
        return def.IsValid ? def.PrinterName : installed.FirstOrDefault();
    }
}
