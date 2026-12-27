using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfPrint.Core.Reading;

namespace PdfPrint.App.Tests;

[Collection("UI")]
public class ViewerTests(UiThread ui)
{
    private const string Columns = "reading-columns-3-pages.pdf", Vertical = "reading-vertical-japanese-3-pages.pdf",
        Blocked = "print-blocked-owner-password-is-owner-test.pdf";

    private static async Task<ViewerWindow> Open(string sample, Action<string>? print = null)
    {
        var viewer = new ViewerWindow(UiThread.Sample(sample), print ?? (_ => { })) { Width = 1300, Height = 850, ShowActivated = false };
        viewer.Show();
        Assert.True(await viewer.LoadAsync());
        await Ready(viewer);
        return viewer;
    }

    private static async Task Ready(ViewerWindow viewer)
    {
        await UiThread.Settle();
        await viewer.Navigation;
        await UiThread.Until(() => viewer.Navigation.IsCompleted && viewer.Canvas.IsUpToDate, "the page is drawn");
    }

    private static async Task Press(ViewerWindow viewer, Key key, bool ctrl = false)
    {
        Assert.True(viewer.HandleKey(key, ctrl, typing: false));
        await Ready(viewer);
    }

    /// <summary>The window's contents as a picture; also saved when PDFPRINT_SCREENSHOTS is set.</summary>
    private static byte[] Picture(ViewerWindow viewer, string name)
    {
        var root = (FrameworkElement)viewer.Content;
        var target = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        target.Render(root);
        if (Environment.GetEnvironmentVariable("PDFPRINT_SCREENSHOTS") is { Length: > 0 } dir)
        {
            Directory.CreateDirectory(dir);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(target));
            using var file = File.Create(Path.Combine(dir, name + ".png"));
            encoder.Save(file);
        }
        var pixels = new byte[target.PixelWidth * target.PixelHeight * 4];
        target.CopyPixels(pixels, target.PixelWidth * 4, 0);
        return pixels;
    }

    private static double DarkShare(byte[] pixels) =>
        Enumerable.Range(0, pixels.Length / 4).Count(i => pixels[i * 4 + 1] < 100) / (pixels.Length / 4.0);

    [Fact]
    public Task Opens_at_full_width_and_draws_the_page() => ui.Run(async () =>
    {
        var viewer = await Open(Columns);
        Assert.Equal(3, viewer.Canvas.Flow.Count);
        Assert.Equal(viewer.Canvas.ActualWidth, viewer.Canvas.BoxOf(0, viewer.Canvas.Scale).Width, 1);
        Assert.Equal(0, viewer.Canvas.OffsetY);
        Assert.InRange(DarkShare(Picture(viewer, "1-open")), 0.02, 0.6);
        viewer.Close();
    });

    [Fact]
    public Task Scrolls_jumps_and_zooms() => ui.Run(async () =>
    {
        var viewer = await Open(Columns);
        await Press(viewer, Key.PageDown);
        Assert.Equal(viewer.Canvas.ActualHeight * 0.9, viewer.Canvas.OffsetY, 1);

        viewer.GoToPage(1);
        Assert.Equal(1, viewer.CurrentPage);
        viewer.GoToPage(99);
        Assert.Equal(2, viewer.CurrentPage);
        await Press(viewer, Key.Home);
        Assert.Equal(0, viewer.CurrentPage);

        double scale = viewer.Canvas.Scale;
        await Press(viewer, Key.OemPlus, ctrl: true);
        Assert.Equal(scale * 1.2, viewer.Canvas.Scale, 3);
        await Press(viewer, Key.OemMinus, ctrl: true);
        await Press(viewer, Key.OemMinus, ctrl: true);
        Assert.Equal(scale / 1.2, viewer.Canvas.Scale, 3);

        // Very large zooms are drawn from the visible part only.
        for (int i = 0; i < 20; i++)
            viewer.Zoom(1.5);
        await Ready(viewer);
        Assert.Equal(PageCanvas.MaxScale, viewer.Canvas.Scale, 3);
        await Press(viewer, Key.D0, ctrl: true);
        Assert.Equal(scale, viewer.Canvas.Scale, 3);
        viewer.Close();
    });

    [Fact]
    public Task Zooming_keeps_the_point_under_the_mouse() => ui.Run(async () =>
    {
        var viewer = await Open(Columns);
        var canvas = viewer.Canvas;
        viewer.GoToPage(1);
        var at = new Point(400, 300);
        (double, double) Under()
        {
            var box = canvas.BoxOf(1, canvas.Scale);
            return ((canvas.OffsetX + at.X - box.X) / canvas.Scale, (canvas.OffsetY + at.Y - box.Y) / canvas.Scale);
        }
        var before = Under();
        viewer.Zoom(2, at);
        Assert.Equal(before.Item1, Under().Item1, 3);
        Assert.Equal(before.Item2, Under().Item2, 3);
        viewer.Close();
    });

    [Fact]
    public Task Page_down_follows_columns_and_page_up_goes_back_the_same_way() => ui.Run(async () =>
    {
        var viewer = await Open(Columns);
        viewer.SetMode(ReadingMode.Columns);
        await Ready(viewer);
        await WalkThereAndBack(viewer, "2-columns", minimum: 12);

        // Page 2 has three columns: each should fill the window in turn, from left to right.
        viewer.GoToPage(1);
        await Ready(viewer);
        var canvas = viewer.Canvas;
        var lefts = new List<double>();
        while (viewer.Position.Page == 1)
        {
            Assert.InRange(canvas.ActualWidth / canvas.Scale, 150, 180); // one column of about 156 points
            double left = canvas.OffsetX - canvas.BoxOf(1, canvas.Scale).X;
            if (lefts.Count == 0 || Math.Abs(lefts[^1] - left) > 5)
                lefts.Add(left);
            await Press(viewer, Key.PageDown);
        }
        Assert.Equal(3, lefts.Count);
        Assert.Equal(lefts.Order(), lefts);

        // Page 3 has no columns, so it's shown at full width.
        Assert.Equal(canvas.ActualWidth, canvas.BoxOf(2, canvas.Scale).Width, 1);

        viewer.Close();
    });

    [Fact]
    public Task Empty_columns_are_skipped() => ui.Run(async () =>
    {
        // Page 1 has text only on the right, page 2 only on the left.
        var viewer = await Open("reading-book-scan-8-pages.pdf");
        viewer.SetMode(ReadingMode.Columns);
        await Ready(viewer);
        var canvas = viewer.Canvas;
        double Left() => (canvas.OffsetX - canvas.BoxOf(viewer.Position.Page, canvas.Scale).X) / canvas.Scale;

        Assert.Equal((0, 0), viewer.Position);
        Assert.InRange(canvas.ActualWidth / canvas.Scale, 310, 325); // one column and its margins
        Assert.InRange(Left(), 330, 342);
        Picture(viewer, "7-empty-left");
        for (int i = 0; i < 10 && viewer.Position.Page == 0; i++)
        {
            Assert.InRange(Left(), 330, 342);
            await Press(viewer, Key.PageDown);
        }
        Assert.Equal((1, 0), viewer.Position);
        Assert.InRange(Left(), 10, 20);
        Picture(viewer, "7-empty-right");
        for (int i = 0; i < 10 && viewer.Position.Page == 1; i++)
        {
            Assert.InRange(Left(), 10, 20);
            await Press(viewer, Key.PageDown);
        }
        Assert.Equal((2, 0), viewer.Position);
        viewer.Close();
    });

    [Fact]
    public Task Vertical_text_starts_with_whole_lines_and_zooming_goes_line_by_line() => ui.Run(async () =>
    {
        var viewer = await Open(Vertical);
        viewer.SetMode(ReadingMode.Vertical);
        await Ready(viewer);

        // The upper block of page 1 (340 points high) fits the window's height.
        Assert.Equal((0, 0), viewer.Position);
        Assert.InRange(viewer.Canvas.ActualHeight / viewer.Canvas.Scale, 340, 365);
        await WalkThereAndBack(viewer, "3-vertical", minimum: 6);

        viewer.Zoom(2);
        await Ready(viewer);
        Assert.Equal((0, 0), viewer.Position);
        Picture(viewer, "4-vertical-zoomed");
        double top = viewer.Canvas.OffsetY, left = viewer.Canvas.OffsetX;
        await Press(viewer, Key.PageDown);
        Assert.True(viewer.Canvas.OffsetY > top, "down the line first");
        Assert.Equal(left, viewer.Canvas.OffsetX, 1);
        for (int i = 0; i < 5 && viewer.Canvas.OffsetY > top + 1; i++)
            await Press(viewer, Key.PageDown);
        Assert.Equal(top, viewer.Canvas.OffsetY, 1);
        Assert.True(viewer.Canvas.OffsetX < left, "then left to the next line");
        viewer.Close();
    });

    [Fact]
    public Task Pages_without_vertical_text_are_shown_at_full_width() => ui.Run(async () =>
    {
        var viewer = await Open(Columns);
        viewer.SetMode(ReadingMode.Vertical);
        await Ready(viewer);
        Assert.Equal(viewer.Canvas.ActualWidth, viewer.Canvas.BoxOf(0, viewer.Canvas.Scale).Width, 1);
        Assert.Contains("vertical text", viewer.NoteText.Text);
        Picture(viewer, "5-vertical-not-found");
        viewer.FitWholeWidth();
        Assert.Equal(ReadingMode.Off, viewer.Mode);
        Assert.Equal("", viewer.NoteText.Text);
        viewer.Close();
    });

    [Fact]
    public Task Keeps_its_place_when_scrolled_by_hand_or_resized() => ui.Run(async () =>
    {
        var viewer = await Open(Columns);
        viewer.SetMode(ReadingMode.Columns);
        viewer.GoToPage(1);
        await Ready(viewer);
        await Press(viewer, Key.PageDown);
        var place = viewer.Position;

        await Press(viewer, Key.Down); // a small scroll, then on from here
        await Press(viewer, Key.PageDown);
        Assert.Equal((place.Page, place.Stop + 1), viewer.Position);

        viewer.Width = 800;
        await Ready(viewer);
        Assert.Equal(1, viewer.Position.Page);
        Assert.InRange(viewer.Canvas.ActualWidth / viewer.Canvas.Scale, 150, 180);
        viewer.Close();
    });

    [Fact]
    public Task Quick_key_presses_are_all_counted() => ui.Run(async () =>
    {
        var viewer = await Open(Vertical);
        viewer.SetMode(ReadingMode.Vertical);
        await Ready(viewer);
        for (int i = 0; i < 3; i++)
            viewer.Move(+1);
        await Ready(viewer);
        var fast = viewer.Position;
        for (int i = 0; i < 3; i++)
            await Press(viewer, Key.PageUp);
        Assert.Equal((0, 0), viewer.Position);
        for (int i = 0; i < 3; i++)
            await Press(viewer, Key.PageDown);
        Assert.Equal(fast, viewer.Position);
        viewer.Close();
    });

    [Fact]
    public Task Shows_a_print_blocked_pdf() => ui.Run(async () =>
    {
        var viewer = await Open(Blocked);
        Assert.Equal(5, viewer.Canvas.Flow.Count);
        Assert.InRange(DarkShare(Picture(viewer, "6-blocked")), 0.001, 0.6);
        viewer.Close();
    });

    [Fact]
    public Task Print_goes_to_the_print_window_with_the_pdf_selected() => ui.Run(async () =>
    {
        string? asked = null;
        var viewer = await Open(Columns, print: p => asked = p);
        viewer.PrintButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.Equal(UiThread.Sample(Columns), asked);

        var main = new MainWindow { ShowActivated = false };
        main.AddFiles([UiThread.Sample(Vertical), UiThread.Sample(Blocked)]);
        main.Show();
        main.SelectFile(asked!);
        var entry = Assert.IsType<FileEntry>(main.FileList.SelectedItem);
        Assert.Equal(asked, entry.Path);
        await UiThread.Until(() => !entry.IsLoading, "the file is read");
        Assert.True(main.ViewButton.IsEnabled);
        Assert.Empty(App.Queue.Jobs); // nothing prints by itself
        main.Close();
        viewer.Close();
    });

    private static async Task WalkThereAndBack(ViewerWindow viewer, string name, int minimum)
    {
        var canvas = viewer.Canvas;
        (int, int, double, double, double) Here() => (viewer.Position.Page, viewer.Position.Stop,
            Math.Round(canvas.Scale, 3), Math.Round(canvas.OffsetX), Math.Round(canvas.OffsetY));

        var there = new List<(int, int, double, double, double)> { Here() };
        Picture(viewer, $"{name}-00");
        for (int i = 1; i < 300; i++)
        {
            await Press(viewer, Key.PageDown);
            if (Here() == there[^1])
                break; // the end
            there.Add(Here());
            if (i < 14)
                Picture(viewer, $"{name}-{i:00}");
        }
        Assert.Equal(2, viewer.Position.Page);
        Assert.InRange(there.Count, minimum, 299);

        var back = new List<(int, int, double, double, double)> { Here() };
        for (int i = 1; i < there.Count; i++)
        {
            await Press(viewer, Key.PageUp);
            back.Add(Here());
        }
        back.Reverse();
        Assert.Equal(there, back);
    }
}
