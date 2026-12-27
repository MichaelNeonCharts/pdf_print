using PdfPrint.Core.Pdf;

namespace PdfPrint.Core.Printing;

public sealed record PrintRequest
{
    public required string FilePath { get; init; }
    public required PrintMode Mode { get; init; }
    public required string PrinterName { get; init; }
    public int Copies { get; init; } = 1;

    /// <summary>e.g. "1-4, 7". Null or empty means all pages.</summary>
    public string? PageRange { get; init; }

    public bool Greyscale { get; init; }

    /// <summary>Print at 100% instead of scaling each page to fit.</summary>
    public bool ActualSize { get; init; }

    /// <summary>Carry on past non-blocking capability issues (e.g. no duplex).</summary>
    public bool IgnoreWarnings { get; init; }

    /// <summary>
    /// The owner password, for a PDF whose author blocked printing. Kept in memory only: never logged,
    /// saved or passed on the command line.
    /// </summary>
    public PdfPassword? OwnerPassword { get; init; }

    /// <summary>Spool to this file instead of the device (used with "Microsoft Print to PDF" in tests).</summary>
    public string? OutputFile { get; init; }
}

public sealed record PrintProgress(int SideIndex, int SideCount, string Message);

public sealed record PrintResult(int Sides, int Sheets, IReadOnlyList<string> Warnings);

/// <summary>A failure with a message fit to show the user.</summary>
public sealed class PrintException(string message, Exception? inner = null) : Exception(message, inner);
