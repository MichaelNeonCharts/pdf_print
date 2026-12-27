namespace PdfPrint.Core;

public enum PrintMode
{
    /// <summary>A4 portrait, one-sided.</summary>
    SingleA4,

    /// <summary>A4 portrait, two-sided, flip on long edge.</summary>
    DuplexA4,

    /// <summary>A4 booklet imposed two-up on A3 landscape, two-sided, flip on short edge.</summary>
    BookletA3,

    /// <summary>A5 booklet imposed two-up on A4 landscape, two-sided, flip on short edge.</summary>
    BookletA4,
}

public static class PrintModeNames
{
    public static bool IsBooklet(this PrintMode mode) => mode is PrintMode.BookletA3 or PrintMode.BookletA4;

    public static bool IsDoubleSided(this PrintMode mode) => mode != PrintMode.SingleA4;

    /// <summary>Name of the paper that goes through the printer: "A4" or "A3".</summary>
    public static string Paper(this PrintMode mode) => mode == PrintMode.BookletA3 ? "A3" : "A4";

    public static bool TryParse(string? value, out PrintMode mode)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "single": case "simplex": case "singlea4":
                mode = PrintMode.SingleA4; return true;
            case "duplex": case "double": case "duplexa4":
                mode = PrintMode.DuplexA4; return true;
            case "booklet": case "booklet-a3": case "bookleta3":
                mode = PrintMode.BookletA3; return true;
            case "booklet-a4": case "bookleta4":
                mode = PrintMode.BookletA4; return true;
            default:
                mode = default; return false;
        }
    }

    public static string CliName(this PrintMode mode) => mode switch
    {
        PrintMode.SingleA4 => "single",
        PrintMode.DuplexA4 => "duplex",
        PrintMode.BookletA3 => "booklet",
        PrintMode.BookletA4 => "booklet-a4",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    public static string DisplayName(this PrintMode mode) => mode switch
    {
        PrintMode.SingleA4 => "Single-sided A4",
        PrintMode.DuplexA4 => "Double-sided A4",
        PrintMode.BookletA3 => "Booklet (A3)",
        PrintMode.BookletA4 => "Booklet (A4)",
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };
}
