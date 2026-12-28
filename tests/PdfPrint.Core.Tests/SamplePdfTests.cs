using PdfPrint.Core.Pdf;
using PdfPrint.Core.Printers;
using PdfPrint.Core.Printing;
using PdfPrint.Core.Reading;
using PdfPrint.Core.Settings;

namespace PdfPrint.Core.Tests;

/// <summary>Reads the PDFs in samples/ through PDFium, and prints one of them.</summary>
[Collection("Prints")]
public class SamplePdfTests
{
    private const string Blocked = "print-blocked-owner-password-is-owner-test.pdf";

    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name);

    [Fact]
    public void Finds_the_columns_of_real_pages()
    {
        using var pdf = PdfDocument.Open(Sample("reading-columns-3-pages.pdf"));
        var pages = new PageAnalyser(pdf);
        Assert.Equal([false, true, true, false, true, true], pages.Blocks(0).Select(b => b.IsColumn));
        Assert.Equal([true, true, true], pages.Blocks(1).Select(b => b.IsColumn));
        Assert.DoesNotContain(pages.Blocks(2), b => b.IsColumn);
        Assert.False(pages.Read(2, ReadingMode.Columns, 0, 1200, 800, 1).Found);
        Assert.Equal(TextDirection.Horizontal, pages.Vertical(0).Direction);
    }

    /// <summary>
    /// Made-up pages with what makes scanned books hard: dirt, a blank side, a dark spine, lines that curve
    /// into it, diagrams beside the text and a page with no running text at all.
    /// </summary>
    [Fact]
    public void Frames_each_side_of_a_scanned_book_and_skips_blank_ones()
    {
        using var pdf = PdfDocument.Open(Sample("reading-book-scan-8-pages.pdf"));
        var pages = new PageAnalyser(pdf);
        (int Left, int Top, int Right, int Bottom)[][] expected =
        [
            [(342, 88, 646, 369)],                          // blank left side
            [(20, 37, 324, 408)],                           // blank right side
            [(20, 98, 324, 175), (342, 94, 646, 327)],      // a short page beside a longer one
            [(20, 37, 324, 479), (342, 37, 646, 469)],      // diagrams and wrapped text
            [(20, 37, 324, 487), (333, 37, 646, 329)],      // spine shadow
            [(20, 37, 324, 80), (333, 76, 646, 411)],       // thin chapter number above a title
            [(22, 42, 296, 514), (333, 42, 618, 514)],      // only diagrams and tables
            [(19, 38, 325, 478), (333, 35, 647, 475)],      // slightly tilted
        ];
        for (int page = 0; page < expected.Length; page++)
            AssertBoxes(expected[page], pages.Blocks(page), $"page {page + 1}");

        // Choosing 2 columns by hand skips the blank side as well.
        AssertBoxes(expected[0], pages.Blocks(0, columns: 2), "page 1, 2 columns");
        AssertBoxes(expected[3], pages.Blocks(3, columns: 2), "page 4, 2 columns");
        Assert.Single(pages.Blocks(3, columns: 1));

        static void AssertBoxes((int Left, int Top, int Right, int Bottom)[] expected, IReadOnlyList<ReadingBlock> actual, string where)
        {
            string found = string.Join(" ", actual.Select(b => $"({b.Box.X:0} {b.Box.Y:0} {b.Box.Right:0} {b.Box.Bottom:0} {b.IsColumn})"));
            Assert.True(expected.Length == actual.Count, $"{where}: found {found}");
            for (int i = 0; i < expected.Length; i++)
            {
                var (e, b) = (expected[i], actual[i]);
                Assert.True(b.IsColumn && Math.Abs(e.Left - b.Box.X) <= 3 && Math.Abs(e.Top - b.Box.Y) <= 3
                    && Math.Abs(e.Right - b.Box.Right) <= 3 && Math.Abs(e.Bottom - b.Box.Bottom) <= 3, $"{where}: expected {e}, found {found}");
            }
        }
    }

    [Fact]
    public void Finds_the_upright_lines_of_real_pages()
    {
        using var pdf = PdfDocument.Open(Sample("reading-vertical-japanese-3-pages.pdf"));
        var pages = new PageAnalyser(pdf);
        int[][] expected = [[28, 28], [28], [32, 32, 32]];
        for (int i = 0; i < 3; i++)
        {
            Assert.True(pdf.CharacterDirections(i).Vertical > 100);
            var (direction, layout) = pages.Vertical(i);
            Assert.Equal(TextDirection.Vertical, direction);
            Assert.Equal(expected[i], layout!.Tiers.Select(t => t.Lines.Count));
        }
    }

    [Fact]
    public void A_part_of_a_page_matches_the_whole()
    {
        using var pdf = PdfDocument.Open(Sample("reading-columns-3-pages.pdf"));
        var whole = pdf.RenderToImage(0, 600, 849, 0, greyscale: false, forPrinting: false);
        var part = pdf.RenderPart(0, 600, 849, 100, 200, 300, 250);
        int different = 0;
        for (int y = 0; y < 250; y++)
            for (int x = 0; x < 300; x++)
                if (Math.Abs(whole.Pixels[(y + 200) * whole.Stride + (x + 100) * 4 + 1] - part.Pixels[y * part.Stride + x * 4 + 1]) > 40)
                    different++;
        Assert.InRange(different, 0, 300 * 250 / 100);
    }

    [Fact]
    public void Only_the_owner_password_lifts_a_print_block()
    {
        using (var pdf = PdfDocument.Open(Sample(Blocked)))
        {
            Assert.False(pdf.CanPrint);
            Assert.Equal(5, pdf.PageCount);
        }
        Assert.True(Assert.Throws<PdfLoadException>(() => PdfDocument.Open(Sample(Blocked), new PdfPassword("wrong"))).WrongPassword);
        using (var pdf = PdfDocument.Open(Sample(Blocked), new PdfPassword("owner-test")))
            Assert.True(pdf.CanPrint);
    }

    [Fact]
    public void Password_never_shows_in_text()
    {
        var password = new PdfPassword("owner-test");
        var request = new PrintRequest { FilePath = "a.pdf", Mode = PrintMode.SingleA4, PrinterName = "P", OwnerPassword = password };
        Assert.DoesNotContain("owner-test", request.ToString());
        Assert.DoesNotContain("owner-test", System.Text.Json.JsonSerializer.Serialize(request));
        var copy = password.Copy();
        password.Clear();
        Assert.Null(password.Value);
        Assert.Equal("owner-test", copy.Value);
    }

    [Fact]
    [Trait("Category", "Integration")]
    public void Blocked_pdf_prints_only_with_the_owner_password()
    {
        const string driver = "Microsoft Print to PDF";
        if (!PrinterDiscovery.InstalledPrinters().Contains(driver)) return;
        using var dir = new TempDir();
        var request = new PrintRequest
        {
            FilePath = Sample(Blocked),
            Mode = PrintMode.SingleA4,
            PrinterName = driver,
            OutputFile = Path.Combine(dir.Path, "out.pdf"),
        };

        var ex = Assert.Throws<PrintException>(() => PdfPrinter.Print(request, new AppSettings()));
        Assert.Contains("doesn't allow printing", ex.Message);
        Assert.Throws<PrintException>(() => PdfPrinter.Print(request with { OwnerPassword = new PdfPassword("wrong") }, new AppSettings()));
        Assert.False(File.Exists(request.OutputFile));

        var result = PdfPrinter.Print(request with { OwnerPassword = new PdfPassword("owner-test") }, new AppSettings());
        Assert.Equal(5, result.Sheets);
        using var printed = PrintToPdfIntegrationTests.OpenPrinted(request.OutputFile);
        Assert.Equal(5, printed.PageCount);
    }
}
