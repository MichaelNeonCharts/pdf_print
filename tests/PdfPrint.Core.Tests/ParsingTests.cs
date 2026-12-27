using PdfPrint.Core.Cli;
using PdfPrint.Core.PageRanges;

namespace PdfPrint.Core.Tests;

public class PageRangeTests
{
    [Theory]
    [InlineData(null, new[] { 0, 1, 2, 3, 4 })]
    [InlineData("", new[] { 0, 1, 2, 3, 4 })]
    [InlineData("1-3", new[] { 0, 1, 2 })]
    [InlineData("1-2, 5", new[] { 0, 1, 4 })]
    [InlineData("4-", new[] { 3, 4 })]
    [InlineData("-2", new[] { 0, 1 })]
    [InlineData("3", new[] { 2 })]
    [InlineData("5,1", new[] { 4, 0 })]
    public void Parses(string? input, int[] expected) =>
        Assert.Equal(expected, PageRange.Parse(input, 5));

    [Theory]
    [InlineData("0")]
    [InlineData("6")]
    [InlineData("3-1")]
    [InlineData("a")]
    [InlineData("1-x")]
    [InlineData(",")]
    public void Rejects(string input) =>
        Assert.Throws<FormatException>(() => PageRange.Parse(input, 5));
}

public class CommandLineTests
{
    [Fact]
    public void No_args_opens_window()
    {
        var o = CommandLineOptions.Parse([], @"C:\work");
        Assert.Equal(CliAction.OpenWindow, o.Action);
        Assert.Empty(o.Files);
    }

    [Fact]
    public void Files_only_open_window_with_absolute_paths()
    {
        var o = CommandLineOptions.Parse(["a.pdf", @"D:\x\b.pdf"], @"C:\work");
        Assert.Equal(CliAction.OpenWindow, o.Action);
        Assert.Equal([@"C:\work\a.pdf", @"D:\x\b.pdf"], o.Files);
    }

    [Fact]
    public void Mode_prints_with_options()
    {
        var o = CommandLineOptions.Parse(["--mode", "booklet", "--printer", "OKI C811(PCL)", "--copies", "2", "--pages", "1-4", "--grey", "f.pdf"], @"C:\w");
        Assert.Equal(CliAction.Print, o.Action);
        Assert.Equal(PrintMode.BookletA3, o.Mode);
        Assert.Equal("OKI C811(PCL)", o.Printer);
        Assert.Equal(2, o.Copies);
        Assert.Equal("1-4", o.Pages);
        Assert.True(o.Greyscale);
        Assert.Equal([@"C:\w\f.pdf"], o.Files);
    }

    [Theory]
    [InlineData("single", PrintMode.SingleA4)]
    [InlineData("duplex", PrintMode.DuplexA4)]
    [InlineData("BOOKLET", PrintMode.BookletA3)]
    [InlineData("booklet-a3", PrintMode.BookletA3)]
    [InlineData("booklet-a4", PrintMode.BookletA4)]
    public void Mode_names(string name, PrintMode expected) =>
        Assert.Equal(expected, CommandLineOptions.Parse(["--mode", name, "x.pdf"], @"C:\").Mode);

    [Fact]
    public void View_opens_the_viewer()
    {
        var o = CommandLineOptions.Parse(["--view", "a.pdf", "b.pdf"], @"C:\w");
        Assert.Equal(CliAction.View, o.Action);
        Assert.Equal([@"C:\w\a.pdf", @"C:\w\b.pdf"], o.Files);
    }

    [Fact]
    public void Register_flags()
    {
        Assert.Equal(CliAction.Register, CommandLineOptions.Parse(["--register"]).Action);
        Assert.True(CommandLineOptions.Parse(["--unregister", "--quiet"]).Quiet);
        Assert.True(CommandLineOptions.Parse(["--register"]).ClassicMenu);
        Assert.False(CommandLineOptions.Parse(["--register", "--no-classic-menu"]).ClassicMenu);
    }

    [Theory]
    [InlineData("--mode", "poster", "a.pdf")]
    [InlineData("--mode", "single")]
    [InlineData("--view")]
    [InlineData("--copies", "0", "a.pdf")]
    [InlineData("--bogus")]
    [InlineData("--printer")]
    public void Rejects_bad_input(params string[] args) =>
        Assert.Throws<ArgumentException>(() => CommandLineOptions.Parse(args, @"C:\"));
}
