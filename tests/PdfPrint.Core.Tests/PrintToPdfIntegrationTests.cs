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

        using var result = PdfDocument.Open(output);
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

        using var result = PdfDocument.Open(output);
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

        using var result = PdfDocument.Open(output);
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
    public void Warns_rather_than_prints_when_duplex_unavailable()
    {
        if (!DriverAvailable) return;
        using var dir = new TempDir();
        var ex = Assert.Throws<PrintException>(() => PdfPrinter.Print(new PrintRequest
        {
            FilePath = TestPdf.WriteA4(dir.Path, 2),
            Mode = PrintMode.DuplexA4,
            PrinterName = Driver,
            OutputFile = Path.Combine(dir.Path, "never.pdf"),
        }, new AppSettings()));
        Assert.Contains("double-sided", ex.Message);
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
            IgnoreWarnings = true, // the PDF driver can't duplex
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
