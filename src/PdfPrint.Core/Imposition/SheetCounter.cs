namespace PdfPrint.Core.Imposition;

/// <summary>Counts sheets of paper (not sides), and says when a job is big enough to ask about first.</summary>
public static class SheetCounter
{
    /// <summary>Jobs that use more sheets than this need a second confirmation.</summary>
    public const int AskAbove = 4;

    /// <summary>Sheets of paper for one copy of one PDF.</summary>
    public static int Sheets(PrintMode mode, int pages) => mode switch
    {
        _ when pages <= 0 => 0,
        PrintMode.SingleA4 => pages,
        PrintMode.DuplexA4 => (pages + 1) / 2,
        PrintMode.BookletA3 or PrintMode.BookletA4 => BookletImposer.SheetCount(pages),
        _ => throw new ArgumentOutOfRangeException(nameof(mode)),
    };

    public static bool NeedsConfirmation(int totalSheets) => totalSheets > AskAbove;

    /// <summary>The second warning. <paramref name="sheets"/> covers every PDF and every copy.</summary>
    /// <param name="justBefore">Sheets from the same burst of right-click prints, asked about or sent moments ago.</param>
    public static string Question(PrintMode mode, string printer, int sheets, int files, int copies, int justBefore = 0)
    {
        string what = $"{Count(files, "PDF")}, {(copies == 1 ? "1 copy" : $"{copies} copies{(files == 1 ? "" : " of each")}")}";
        string before = justBefore > 0 ? $"\nThis comes on top of {Count(justBefore, "sheet")} a moment ago." : "";
        return $"This will use {Count(sheets, "sheet")} of {mode.Paper()} paper on {printer}.\n" +
               $"{mode.DisplayName()}: {what}.{before}\n\nPrint {(sheets == 1 ? "it" : $"all {sheets} sheets")}?";
    }

    public static string Count(int n, string unit) => n == 1 ? $"1 {unit}" : $"{n} {unit}s";
}
