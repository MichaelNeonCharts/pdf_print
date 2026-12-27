using System.Drawing.Printing;
using PdfPrint.Core.Printers;

namespace PdfPrint.Core.Tests;

public class PrinterCapabilitiesTests
{
    private static readonly PaperSize A4 = new("A4", 827, 1169), A3 = new("A3", 1169, 1654);

    private static PrinterCapabilities Printer(bool? duplex, bool a4 = true, bool a3 = true, bool knowsPaper = true, bool file = false) => new()
    {
        Name = "Test",
        IsValid = true,
        CanDuplex = duplex,
        KnowsPaper = knowsPaper,
        A4 = a4 ? A4 : null,
        A3 = a3 ? A3 : null,
        SavesToFile = file,
    };

    private static LayoutSupport[] All(PrinterCapabilities p) =>
        [.. new[] { PrintMode.SingleA4, PrintMode.DuplexA4, PrintMode.BookletA3, PrintMode.BookletA4 }.Select(m => p.Check(m).Support)];

    private const LayoutSupport Yes = LayoutSupport.Yes, No = LayoutSupport.No, Unsure = LayoutSupport.Unsure;

    [Fact]
    public void An_a3_duplex_printer_does_everything() => Assert.Equal([Yes, Yes, Yes, Yes], All(Printer(true)));

    [Fact]
    public void Without_a3_only_the_a3_booklet_goes() => Assert.Equal([Yes, Yes, No, Yes], All(Printer(true, a3: false)));

    [Fact]
    public void Without_duplex_only_single_sided_is_left() => Assert.Equal([Yes, No, No, No], All(Printer(false)));

    [Fact]
    public void Without_a4_only_the_a3_booklet_is_left() => Assert.Equal([No, No, Yes, No], All(Printer(true, a4: false)));

    [Fact]
    public void Silence_from_the_driver_blocks_nothing()
    {
        Assert.Equal([Yes, Unsure, Unsure, Unsure], All(Printer(null)));
        Assert.Equal([Unsure, Unsure, Unsure, Unsure], All(PrinterCapabilities.Unknown("Test")));
        Assert.Contains("didn't say", PrinterCapabilities.Unknown("Test").Check(PrintMode.BookletA3).Detail);
        Assert.Equal(PaperKind.A3, PrinterCapabilities.Unknown("Test").PaperFor(PrintMode.BookletA3)!.Kind);
        Assert.Equal(PaperKind.A4, PrinterCapabilities.Unknown("Test").PaperFor(PrintMode.BookletA4)!.Kind);
    }

    [Fact]
    public void Saving_to_a_file_needs_no_duplex_unit()
    {
        Assert.Equal([Yes, Unsure, Unsure, Unsure], All(Printer(false, file: true)));
        Assert.Contains("short edge", Printer(false, file: true).Check(PrintMode.BookletA4).Detail);
        Assert.Contains("long edge", Printer(false, file: true).Check(PrintMode.DuplexA4).Detail);
        Assert.True(PrinterCapabilities.IsFilePort("PORTPROMPT:"));
        Assert.False(PrinterCapabilities.IsFilePort("IP_192.0.2.1"));
        Assert.False(PrinterCapabilities.IsFilePort(null));
    }

    [Fact]
    public void A_refusal_always_has_a_reason()
    {
        foreach (var p in new[] { Printer(false), Printer(true, a3: false), Printer(true, a4: false), new PrinterCapabilities { Name = "Gone", IsValid = false } })
        {
            foreach (var mode in Enum.GetValues<PrintMode>())
            {
                var check = p.Check(mode);
                if (check.Support == No)
                    Assert.False(string.IsNullOrEmpty(check.Short) || string.IsNullOrEmpty(check.Detail));
            }
        }
    }

    [Fact]
    public void A_missing_printer_can_do_nothing()
    {
        var caps = PrinterCapabilities.Query("No Such Printer 12345");
        Assert.False(caps.IsValid);
        Assert.Equal([No, No, No, No], All(caps));
        Assert.Null(caps.Nearest(PrintMode.BookletA3));
    }

    [Fact]
    public void The_usual_layout_gives_way_to_the_nearest_simpler_one()
    {
        Assert.Equal(PrintMode.BookletA3, Printer(true).Nearest(PrintMode.BookletA3));
        Assert.Equal(PrintMode.BookletA4, Printer(true, a3: false).Nearest(PrintMode.BookletA3));
        Assert.Equal(PrintMode.SingleA4, Printer(false).Nearest(PrintMode.BookletA3));
        Assert.Equal(PrintMode.SingleA4, Printer(false).Nearest(PrintMode.DuplexA4));
        Assert.Equal(PrintMode.DuplexA4, Printer(true).Nearest(PrintMode.DuplexA4));
        Assert.Null(Printer(true, a4: false).Nearest(PrintMode.SingleA4)); // never jumps to A3 by itself
    }

    [Fact]
    public void First_choice_is_the_last_printer_then_the_oki_then_the_windows_default()
    {
        string[] installed = ["Fax", "OKI C811(PCL)", "Desk"];
        Assert.Equal("Desk", PrinterDiscovery.ChoosePrinter("Desk", installed, "Fax"));
        Assert.Equal("OKI C811(PCL)", PrinterDiscovery.ChoosePrinter("Removed", installed, "Fax"));
        Assert.Equal("Fax", PrinterDiscovery.ChoosePrinter(null, ["Desk", "Fax"], "Fax"));
        Assert.Null(PrinterDiscovery.ChoosePrinter(null, [], null));
    }
}
