using PdfPrint.Core.Pdf;
using PdfPrint.Core.Printers;
using PdfPrint.Core.Printing;
using PdfPrint.Core.Settings;

namespace PdfPrint.Core.Tests;

/// <summary>
/// End-to-end: print through the built-in "Microsoft Print to PDF" driver to a file, then
/// render the result and identify each page by its grey level. No real printer is touched.
/// If the driver isn't installed (e.g. some CI images) the tests return early.
/// </summary>
[Trait("Category", "Integration")]
[Collection("Prints")] // one job at a time, as in the app: two at once can leave the first file unfinished
public class PrintToPdfIntegrationTests
{
    private const string Driver = "Microsoft Print to PDF";
    private const int Tolerance = 12;
    private const int White = 255;

    private static bool DriverAvailable => PrinterDiscovery.InstalledPrinters().Contains(Driver);

    public static TheoryData<RenderMethod> Methods => [RenderMethod.Vector, RenderMethod.Bitmap];

    [Fact]
    public void Can_open_and_render_test_pdf()
    {
        using var dir = new TempDir();
        using var pdf = PdfDocument.Open(TestPdf.WriteA4(dir.Path, 3));
        Assert.Equal(3, pdf.PageCount);
        Assert.True(pdf.CanPrint);
        AssertPage(2, Sample(pdf.RenderThumbnail(1, 100, 100), 0.5, 0.5), "thumbnail");
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public void Booklet_of_five_pages_is_ordered_and_padded(RenderMethod method)
    {
        if (!DriverAvailable) return;
        using var dir = new TempDir();
        var output = PrintTo(dir, TestPdf.WriteA4(dir.Path, 5), PrintMode.BookletA3, method);

        using var result = OpenPrinted(output);
        Assert.Equal(4, result.PageCount); // 2 sheets × 2 sides

        var (w, h) = result.PageSize(0);
        Assert.Equal(1190.55, w, 2.0); // A3 landscape
        Assert.Equal(841.89, h, 2.0);

        // Expected (left, right) per side; null = blank. See docs/booklet-imposition.md.
        int?[][] expected = [[null, 1], [2, null], [null, 3], [4, 5]];
        for (int side = 0; side < 4; side++)
        {
            var img = result.RenderThumbnail(side, 600, 600);
            AssertPage(expected[side][0], Sample(img, 0.25, 0.5), $"side {side + 1} left");
            AssertPage(expected[side][1], Sample(img, 0.75, 0.5), $"side {side + 1} right");
        }
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public void Duplex_a4_prints_pages_in_order(RenderMethod method)
    {
        if (!DriverAvailable) return;
        using var dir = new TempDir();
        var output = PrintTo(dir, TestPdf.WriteA4(dir.Path, 3), PrintMode.DuplexA4, method);

        using var result = OpenPrinted(output);
        Assert.Equal(3, result.PageCount);
        var (w, h) = result.PageSize(0);
        Assert.Equal(595.28, w, 2.0);
        Assert.Equal(841.89, h, 2.0);
        for (int i = 0; i < 3; i++)
            AssertPage(i + 1, Sample(result.RenderThumbnail(i, 300, 300), 0.5, 0.5), $"page {i + 1}");
    }

    [Fact]
    public void Page_range_and_landscape_pages_are_handled()
    {
        if (!DriverAvailable) return;
        using var dir = new TempDir();
        var src = TestPdf.Write(Path.Combine(dir.Path, "mixed.pdf"),
            (TestPdf.A4W, TestPdf.A4H, TestPdf.GreyFor(1)),
            (TestPdf.A4H, TestPdf.A4W, TestPdf.GreyFor(2)), // landscape
            (TestPdf.A4W, TestPdf.A4H, TestPdf.GreyFor(3)));
        var output = PrintTo(dir, src, PrintMode.SingleA4, RenderMethod.Vector, pages: "2-3");

        using var result = OpenPrinted(output);
        Assert.Equal(2, result.PageCount);
        var (w, h) = result.PageSize(0);
        Assert.True(h > w, "output stays A4 portrait");
        AssertPage(2, Sample(result.RenderThumbnail(0, 300, 300), 0.5, 0.5), "rotated landscape page");
        AssertPage(3, Sample(result.RenderThumbnail(1, 300, 300), 0.5, 0.5), "page 3");
    }

    [Fact]
    public void Blocking_issue_for_missing_printer()
    {
        using var dir = new TempDir();
        var ex = Assert.Throws<PrintException>(() => PdfPrinter.Print(new PrintRequest
        {
            FilePath = TestPdf.WriteA4(dir.Path, 1),
            Mode = PrintMode.SingleA4,
            PrinterName = "No Such Printer 12345",
        }, new AppSettings()));
        Assert.Contains("can't be found", ex.Message);
    }

    [Fact]
    public void Refuses_a_layout_the_printer_cannot_do()
    {
        using var dir = new TempDir();
        string output = Path.Combine(dir.Path, "never.pdf");
        var request = new PrintRequest
        {
            FilePath = TestPdf.WriteA4(dir.Path, 2),
            Mode = PrintMode.DuplexA4,
            PrinterName = Driver,
            OutputFile = output,
        };
        var simplexOnly = new PrinterCapabilities { Name = Driver, IsValid = true, CanDuplex = false };
        var ex = Assert.Throws<PrintException>(() => PdfPrinter.Print(request, new AppSettings(), simplexOnly));
        Assert.Contains("double-sided", ex.Message);
        Assert.Contains("Nothing was printed", ex.Message);
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void The_pdf_driver_is_recognised_as_saving_files()
    {
        if (!DriverAvailable) return;
        var caps = PrinterCapabilities.Query(Driver);
        Assert.True(caps.IsValid);
        Assert.True(caps.KnowsPaper);
        Assert.NotNull(caps.A4);
        Assert.NotNull(caps.A3);
        Assert.True(caps.SavesToFile);
        Assert.Equal(LayoutSupport.Yes, caps.Check(PrintMode.SingleA4).Support);
        Assert.Equal(LayoutSupport.Unsure, caps.Check(PrintMode.BookletA4).Support);
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public void A4_booklet_is_ordered_padded_and_on_a4(RenderMethod method)
    {
        if (!DriverAvailable) return;
        using var dir = new TempDir();
        var output = PrintTo(dir, TestPdf.WriteA4(dir.Path, 5), PrintMode.BookletA4, method);
        AssertBooklet(output, 841.89, 595.28);
    }

    [Theory]
    [InlineData(PrintMode.BookletA3, 1190.55, 841.89)]
    [InlineData(PrintMode.BookletA4, 841.89, 595.28)]
    public void A_driver_that_lists_no_paper_still_gets_the_right_size(PrintMode mode, double width, double height)
    {
        if (!DriverAvailable) return;
        using var dir = new TempDir();
        string output = Path.Combine(dir.Path, "unknown.pdf");
        PdfPrinter.Print(new PrintRequest
        {
            FilePath = TestPdf.WriteA4(dir.Path, 5),
            Mode = mode,
            PrinterName = Driver,
            OutputFile = output,
        }, new AppSettings(), PrinterCapabilities.Unknown(Driver));
        AssertBooklet(output, width, height);
    }

    [Fact]
    public void Actual_size_never_lets_pages_overlap_in_an_a4_booklet()
    {
        if (!DriverAvailable) return;
        using var dir = new TempDir();
        string output = Path.Combine(dir.Path, "actual.pdf");
        PdfPrinter.Print(new PrintRequest
        {
            FilePath = TestPdf.WriteA4(dir.Path, 5),
            Mode = PrintMode.BookletA4,
            PrinterName = Driver,
            ActualSize = true,
            OutputFile = output,
        }, new AppSettings());
        AssertBooklet(output, 841.89, 595.28);
    }

    /// <summary>A five-page booklet: 2 landscape sheets, 4 sides. See docs/booklet-imposition.md.</summary>
    private static void AssertBooklet(string output, double width, double height)
    {
        using var result = OpenPrinted(output);
        Assert.Equal(4, result.PageCount);
        int?[][] expected = [[null, 1], [2, null], [null, 3], [4, 5]];
        for (int side = 0; side < 4; side++)
        {
            var (w, h) = result.PageSize(side);
            Assert.Equal(width, w, 2.0);
            Assert.Equal(height, h, 2.0);
            var img = result.RenderThumbnail(side, 600, 600);
            for (int half = 0; half < 2; half++)
            {
                // Near both edges of the half as well as its middle, so an overlap would show.
                foreach (double x in new[] { 0.06, 0.25, 0.44 })
                    AssertPage(expected[side][half], Sample(img, half * 0.5 + x, 0.5), $"side {side + 1}, half {half + 1}, at {x}");
            }
        }
    }

    /// <summary>
    /// Printing returns once the job is with the spooler, which can still be writing the file. A PDF ends
    /// with %%EOF, so wait for that before opening it.
    /// </summary>
    internal static PdfDocument OpenPrinted(string output)
    {
        var limit = DateTime.UtcNow.AddSeconds(20);
        while (!IsComplete(output) && DateTime.UtcNow < limit)
            Thread.Sleep(50);
        Assert.True(IsComplete(output), $"Windows didn't finish the file: {new FileInfo(output).Length} bytes after 20 seconds");
        return PdfDocument.Open(output);
    }

    private static bool IsComplete(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            var end = new byte[Math.Min(file.Length, 64)];
            file.Seek(-end.Length, SeekOrigin.End);
            file.ReadExactly(end);
            return System.Text.Encoding.ASCII.GetString(end).Contains("%%EOF");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false; // not there yet, or still open for writing
        }
    }

    private static string PrintTo(TempDir dir, string source, PrintMode mode, RenderMethod method, string? pages = null)
    {
        var output = Path.Combine(dir.Path, $"out-{mode}-{method}.pdf");
        var result = PdfPrinter.Print(new PrintRequest
        {
            FilePath = source,
            Mode = mode,
            PrinterName = Driver,
            PageRange = pages,
            OutputFile = output,
        }, new AppSettings { RenderMethod = method, BitmapDpi = 150 });

        Assert.True(File.Exists(output), "spooled file was written");
        Assert.True(result.Sides > 0);
        return output;
    }

    private static void AssertPage(int? expectedPage, int actual, string where)
    {
        int expected = expectedPage is { } n ? TestPdf.PixelFor(n) : White;
        Assert.True(Math.Abs(expected - actual) <= Tolerance,
            $"{where}: expected {(expectedPage is null ? "blank" : $"page {expectedPage}")} (≈{expected}) but pixel was {actual}");
    }

    /// <summary>Green channel at a relative position (pages are grey so any channel will do).</summary>
    private static int Sample(PageImage img, double fx, double fy)
    {
        int x = (int)(img.Width * fx), y = (int)(img.Height * fy);
        return img.Pixels[y * img.Stride + x * 4 + 1];
    }
}
