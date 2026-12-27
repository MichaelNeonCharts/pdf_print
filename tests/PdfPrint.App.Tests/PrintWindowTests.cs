using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using PdfPrint.App.Services;
using PdfPrint.Core;
using PdfPrint.Core.Printing;

namespace PdfPrint.App.Tests;

/// <summary>The print window with made-up printers. Nothing is printed: requests are only collected.</summary>
[Collection("UI")]
public class PrintWindowTests(UiThread ui)
{
    private const string EightPages = "reading-book-scan-8-pages.pdf", ThreePages = "reading-columns-3-pages.pdf";

    private static async Task<MainWindow> Open(params string[] samples)
    {
        var main = new MainWindow { ShowActivated = false };
        main.Show();
        main.AddFiles(samples.Select(UiThread.Sample));
        await UiThread.Until(() => main.FileList.Items.Cast<FileEntry>().All(f => !f.IsLoading), "the files are read");
        await UiThread.Settle();
        return main;
    }

    private static async Task Choose(MainWindow main, string printer)
    {
        main.PrinterBox.SelectedItem = main.PrinterBox.Items.Cast<MainWindow.PrinterChoice>().Single(p => p.Name == printer);
        await UiThread.Settle();
    }

    private static void Press(ButtonBase button)
    {
        Assert.True(button.IsEnabled, $"{button.Name} is enabled");
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    }

    /// <summary>Presses Print and waits out the double-click guard.</summary>
    private static async Task Print(MainWindow main)
    {
        Press(main.PrintButton);
        await UiThread.Until(() => main.PrintButton.IsEnabled, "Print can be pressed again");
    }

    private static bool[] Enabled(MainWindow m) => [m.SingleButton.IsEnabled, m.DuplexButton.IsEnabled, m.BookletButton.IsEnabled, m.BookletA4Button.IsEnabled];

    [Fact]
    public Task Starts_with_the_windows_default_and_everything_it_can_do() => ui.Run(async () =>
    {
        var main = await Open(EightPages);
        Assert.Contains("Windows default", main.PrinterBox.SelectedItem.ToString());
        Assert.Equal([true, true, true, true], Enabled(main));
        Assert.Equal(Visibility.Collapsed, main.PrinterNote.Visibility);
        Assert.Contains("Double-sided A4 on " + UiThread.Office, main.Summary.Text);
        Assert.Equal("2 A3 sheets, folds to A4", main.BookletInfo.Text);
        Assert.Equal("2 sheets, folds to A5", main.BookletA4Info.Text);
        UiThread.Picture(main, "8-print-all-layouts");
        main.Close();
    });

    [Fact]
    public Task Changing_printer_greys_out_layouts_and_brings_the_usual_one_back() => ui.Run(async () =>
    {
        var main = await Open(EightPages);
        Press(main.BookletButton);
        Assert.Contains("Booklet (A3)", main.Summary.Text);

        await Choose(main, UiThread.Desk);
        Assert.Equal([true, true, false, true], Enabled(main));
        Assert.Equal("No A3 paper", main.BookletInfo.Text);
        Assert.NotNull(main.BookletButton.ToolTip);
        Assert.Contains("Booklet (A4) on " + UiThread.Desk, main.Summary.Text);
        Assert.Contains("Booklet (A3) isn't available", main.PrinterNote.Text);
        UiThread.Picture(main, "8-print-no-a3");

        await Choose(main, UiThread.Label);
        Assert.Equal([true, false, false, false], Enabled(main));
        Assert.Contains("Single-sided A4 on", main.Summary.Text);
        UiThread.Picture(main, "8-print-one-sided");

        await Print(main);
        Assert.Empty(UiThread.Printed); // 8 sheets: asked, and the answer was no
        Assert.Single(UiThread.Questions);

        await Choose(main, UiThread.Office);
        Assert.Contains("Booklet (A3) on " + UiThread.Office, main.Summary.Text);
        Assert.Equal(Visibility.Collapsed, main.PrinterNote.Visibility);
        main.Close();
    });

    [Fact]
    public Task Printing_with_a_stand_in_layout_keeps_the_usual_one() => ui.Run(async () =>
    {
        var main = await Open(ThreePages);
        Press(main.BookletButton);
        await Choose(main, UiThread.Desk);
        await Print(main);
        Assert.Equal(PrintMode.BookletA4, Assert.Single(UiThread.Printed).Mode);
        Assert.Equal(PrintMode.BookletA3, App.Settings.LastMode);
        main.Close();
    });

    [Fact]
    public Task A_silent_driver_blocks_nothing_but_says_so() => ui.Run(async () =>
    {
        var main = await Open(ThreePages);
        await Choose(main, UiThread.Silent);
        Assert.Equal([true, true, true, true], Enabled(main));
        Assert.Contains("didn't say", main.PrinterNote.Text);
        await Print(main);
        Assert.Single(UiThread.Printed);
        main.Close();
    });

    [Fact]
    public Task Without_a4_paper_the_user_has_to_choose() => ui.Run(async () =>
    {
        var main = await Open(ThreePages);
        await Choose(main, UiThread.Letter);
        Assert.Equal([false, false, false, false], Enabled(main));
        Assert.False(main.PrintButton.IsEnabled);
        Assert.Contains("isn't available", main.PrinterNote.Text);
        main.Close();
    });

    [Fact]
    public Task Nothing_prints_while_the_printer_is_being_checked() => ui.Run(async () =>
    {
        var slow = new TaskCompletionSource<PdfPrint.Core.Printers.PrinterCapabilities>();
        App.QueryPrinter = name => name == UiThread.Desk ? slow.Task : Task.FromResult(UiThread.Fake(name));
        var main = await Open(ThreePages);
        await Choose(main, UiThread.Desk);
        Assert.False(main.PrintButton.IsEnabled);
        Assert.Contains("Checking", main.Summary.Text);

        await Choose(main, UiThread.Office); // changed their mind; the late answer must not count
        slow.SetResult(UiThread.Fake(UiThread.Label));
        await UiThread.Settle();
        Assert.Equal([true, true, true, true], Enabled(main));
        Assert.True(main.PrintButton.IsEnabled);
        main.Close();
    });

    [Fact]
    public Task Four_sheets_print_and_five_are_asked_about() => ui.Run(async () =>
    {
        var main = await Open(EightPages); // double-sided: 4 sheets
        await Print(main);
        Assert.Empty(UiThread.Questions);
        Assert.Single(UiThread.Printed);

        main.PagesBox.Text = "1-8, 1"; // 9 sides: 5 sheets
        await Print(main);
        Assert.Contains("5 sheets of A4", Assert.Single(UiThread.Questions));
        Assert.Single(UiThread.Printed); // answered no

        UiThread.Answer = true;
        await Print(main);
        Assert.Equal(2, UiThread.Printed.Count);
        main.Close();
    });

    [Fact]
    public Task Copies_and_every_file_count_towards_the_warning() => ui.Run(async () =>
    {
        var main = await Open(EightPages, ThreePages); // double-sided: 4 + 2 sheets
        await Print(main);
        Assert.Contains("6 sheets", UiThread.Questions[0]);
        Assert.Contains("2 PDFs", UiThread.Questions[0]);

        main.CopiesBox.Text = "3";
        await Print(main);
        Assert.Contains("18 sheets", UiThread.Questions[1]);
        Assert.Contains("18 A4 sheets (3 copies of 6)", main.Summary.Text);
        Assert.Empty(UiThread.Printed);
        main.Close();
    });

    [Fact]
    public Task Help_opens_the_page_that_ships_with_the_app() => ui.Run(async () =>
    {
        var main = await Open();
        Press(main.HelpButton);
        string page = System.IO.File.ReadAllText(Assert.Single(UiThread.Opened));
        Assert.Contains("PDF View/Print", page);
        Assert.DoesNotContain("src=\"http", page); // nothing to fetch, so it works offline
        main.Close();
    });

    /// <summary>docs/instructions.md is the text; docs/instructions.html is made from it and shipped.</summary>
    [Fact]
    public void Both_copies_of_the_instructions_say_the_same()
    {
        string Words(string s) => string.Concat(System.Net.WebUtility.HtmlDecode(s).Where(char.IsLetterOrDigit));
        string html = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "Instructions.html"));
        html = Words(System.Text.RegularExpressions.Regex.Replace(html[html.IndexOf("<body", StringComparison.Ordinal)..], "<[^>]+>", ""));
        foreach (string line in System.IO.File.ReadLines(System.IO.Path.Combine(AppContext.BaseDirectory, "instructions.md")).Where(l => !l.StartsWith("![")))
        {
            string text = Words(System.Text.RegularExpressions.Regex.Replace(line, @"^\s*\d+\. ", ""));
            Assert.True(html.Contains(text), $"Instructions.html lacks: {line}. Run scripts/make-instructions.py.");
        }
    }

    [Fact]
    public Task Pictures_for_the_instructions() => ui.Run(async () =>
    {
        App.ListPrinters = () => ["Office printer"];
        App.DefaultPrinter = () => "Office printer";
        App.QueryPrinter = _ => Task.FromResult(UiThread.Fake(UiThread.Office));
        var main = await Open(ThreePages);
        main.Width = 760;
        main.Height = 600;
        await UiThread.Settle();
        UiThread.Picture(main, "8-help-print");
        main.Close();

        var viewer = new ViewerWindow(UiThread.Sample(ThreePages), _ => { }) { Width = 860, Height = 560, ShowActivated = false };
        viewer.Show();
        Assert.True(await viewer.LoadAsync());
        viewer.ColumnsButton.IsChecked = true;
        Press(viewer.ColumnsButton);
        await UiThread.Settle();
        await viewer.Navigation;
        await UiThread.Until(() => viewer.Navigation.IsCompleted && viewer.Canvas.IsUpToDate, "the page is drawn");
        Assert.True(viewer.HandleKey(System.Windows.Input.Key.PageDown, ctrl: false, typing: false)); // past the title, to column 1
        await viewer.Navigation;
        await UiThread.Until(() => viewer.Navigation.IsCompleted && viewer.Canvas.IsUpToDate, "the column is drawn");
        UiThread.Picture(viewer, "8-help-columns", margin: 0);
        viewer.Close();
    });

    [Fact]
    public void Licences_and_copyright_travel_with_the_app()
    {
        string dir = AppContext.BaseDirectory;
        Assert.Contains("Copyright (c) 2026 Michael Reeves", System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "LICENSE.txt")));
        Assert.Contains("PDFium", System.IO.File.ReadAllText(System.IO.Path.Combine(dir, "THIRD-PARTY-NOTICES.txt")));
        var version = System.Diagnostics.FileVersionInfo.GetVersionInfo(typeof(MainWindow).Assembly.Location);
        Assert.Equal("Copyright (c) 2026 Michael Reeves", version.LegalCopyright);
    }

    // ---- Right-click and command line -------------------------------------------------

    private static PrintRequest Request(int sheets) => new() { FilePath = $"{sheets}.pdf", Mode = PrintMode.DuplexA4, PrinterName = UiThread.Office };

    private static DirectPrint Direct() => new(
        group => Task.FromResult(group.Sum(r => int.Parse(System.IO.Path.GetFileNameWithoutExtension(r.FilePath)))),
        question => App.Confirm(null, question), r => App.Enqueue(r), TimeSpan.FromMilliseconds(150));

    [Fact]
    public Task Right_click_small_job_prints_without_a_question() => ui.Run(async () =>
    {
        await Direct().AddAsync([Request(4)]);
        Assert.Empty(UiThread.Questions);
        Assert.Single(UiThread.Printed);
    });

    [Fact]
    public Task Right_click_files_arriving_one_by_one_are_one_job() => ui.Run(async () =>
    {
        var direct = Direct();
        bool finished = false;
        direct.Finished += (_, _) => finished = true;
        var first = direct.AddAsync([Request(2)]);
        await Task.Delay(50);
        await direct.AddAsync([Request(2)]);
        await direct.AddAsync([Request(2)]);
        Assert.True(direct.IsBusy);
        await first;
        Assert.Contains("6 sheets", Assert.Single(UiThread.Questions));
        Assert.Contains("3 PDFs", UiThread.Questions[0]);
        Assert.Empty(UiThread.Printed);
        Assert.True(finished);
        Assert.False(direct.IsBusy);
    });

    [Fact]
    public Task Right_click_stragglers_do_not_slip_past_the_warning() => ui.Run(async () =>
    {
        var direct = Direct();
        UiThread.Answer = true;
        await direct.AddAsync([Request(3)]);
        Assert.Empty(UiThread.Questions);
        await direct.AddAsync([Request(2)]);
        Assert.Contains("on top of 3 sheets", Assert.Single(UiThread.Questions));
        Assert.Equal(2, UiThread.Printed.Count);
    });

    [Fact]
    public Task Right_click_counting_reads_the_real_files() => ui.Run(async () =>
    {
        // A made-up printer name isn't installed, so nothing would print and nothing is counted.
        var missing = new PrintRequest { FilePath = UiThread.Sample(EightPages), Mode = PrintMode.SingleA4, PrinterName = "No Such Printer 12345" };
        Assert.Equal(0, await DirectPrint.CountSheetsAsync([missing]));

        const string driver = "Microsoft Print to PDF";
        if (!PdfPrint.Core.Printers.PrinterDiscovery.InstalledPrinters().Contains(driver)) return;
        var ok = missing with { PrinterName = driver, Copies = 2 };
        var blocked = ok with { FilePath = UiThread.Sample("print-blocked-owner-password-is-owner-test.pdf") };
        var gone = ok with { FilePath = UiThread.Sample("not-there.pdf") };
        Assert.Equal(16, await DirectPrint.CountSheetsAsync([ok, blocked, gone]));
        Assert.Equal(2, await DirectPrint.CountSheetsAsync([ok with { Mode = PrintMode.BookletA4, PageRange = "1-4" }]));
    });
}
