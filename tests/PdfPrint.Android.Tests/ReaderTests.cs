using PdfPrint.Core.Reading;
using PdfPrint.Droid;

namespace PdfPrint.Android.Tests;

/// <summary>A phone held upright (412 × 800 dp) showing A4 pages with two columns each.</summary>
public class ReaderTests
{
    private const double PageWidth = 595, PageHeight = 842;

    private static readonly ReadingBlock[] TwoColumns =
        [new(new PageBox(50, 60, 240, 720), true), new(new PageBox(306, 60, 240, 720), true)];

    private static readonly VerticalLayout Upright = new(10,
        [new TextTier(new PageBox(50, 60, 495, 340), [.. Enumerable.Range(0, 28).Select(i => (Left: 536.0 - 17 * i - 9, Right: 536.0 - 17 * i))])], null);

    private static Task<PageReading> Look(int page, ReadingMode mode, int columns, double width, double height, double zoom) =>
        Task.FromResult(mode == ReadingMode.Vertical
            ? new PageReading(ReadingStops.ForVertical(Upright, PageWidth, width, height, zoom), true)
            : page == 3 // a page without columns
                ? new PageReading(ReadingStops.ForWholePage(PageWidth, PageHeight, width, height), false)
                : new PageReading(ReadingStops.ForBlocks(TwoColumns, PageWidth, PageHeight, width, height), true));

    private static Reader Open(int pages = 5, double width = 412, double height = 800,
        Func<int, ReadingMode, int, double, double, double, Task<PageReading>>? look = null)
    {
        var reader = new Reader(look ?? Look);
        reader.Resize(width, height);
        reader.Show(new PageFlow(Enumerable.Repeat((PageWidth, PageHeight), pages)));
        return reader;
    }

    private static (int, int, double, double) Place(Reader r) => (r.CurrentPage, r.Step?.Index ?? -1, Math.Round(r.OffsetX, 3), Math.Round(r.OffsetY, 3));

    [Fact]
    public void Starts_at_the_top_with_the_page_as_wide_as_the_screen()
    {
        var r = Open();
        Assert.Equal(412 / PageWidth, r.Scale, 6);
        Assert.Equal((0, -1, 0, 0), Place(r));
        Assert.Null(r.Step);
    }

    [Fact]
    public void Columns_go_down_each_column_then_to_the_next_page_and_back_the_same_way()
    {
        var r = Open(pages: 3);
        r.SetMode(ReadingMode.Columns);
        Assert.Equal(412 / 252.0, r.Scale, 6); // the column and its margins fill the width
        var places = new List<(int, int, double, double)> { Place(r) };
        for (int i = 0; i < 40; i++)
        {
            r.Move(+1);
            if (Place(r) != places[^1])
                places.Add(Place(r));
        }
        int each = r.Step!.Value.Count;
        Assert.Equal(3 * each, places.Count);
        Assert.Equal((2, each - 1), (places[^1].Item1, places[^1].Item2));
        Assert.Equal(places.Count, places.Distinct().Count());

        for (int i = places.Count - 2; i >= 0; i--)
        {
            r.Move(-1);
            Assert.Equal(places[i], Place(r));
        }
    }

    [Fact]
    public void Without_columns_the_page_is_shown_at_full_width_and_says_so()
    {
        var r = Open();
        r.SetMode(ReadingMode.Columns);
        r.GoToPage(3);
        Assert.False(r.Found);
        Assert.Equal(412 / PageWidth, r.Scale, 6);
        r.Move(+1);
        Assert.True(r.Found);
        Assert.Equal(4, r.CurrentPage);
    }

    [Fact]
    public void A_step_after_scrolling_by_hand_starts_from_the_nearest_place()
    {
        var r = Open();
        r.SetMode(ReadingMode.Columns);
        r.Move(+1);
        var second = Place(r);
        r.Move(+1);
        var third = Place(r);
        r.Move(-1);
        r.ScrollTo(r.OffsetX + 5, r.OffsetY - 40);
        Assert.Null(r.Step);
        r.Move(+1);
        Assert.Equal(third, Place(r));
        r.Move(-1);
        Assert.Equal(second, Place(r));
    }

    /// <summary>What's on the screen of the page being read, in points.</summary>
    private static PageBox Seen(Reader r)
    {
        var box = r.BoxOf(r.CurrentPage);
        return new PageBox((r.OffsetX - box.X) / r.Scale, (r.OffsetY - box.Y) / r.Scale, r.Width / r.Scale, r.Height / r.Scale);
    }

    [Theory]
    [InlineData(ReadingMode.Columns, 1.0)]
    [InlineData(ReadingMode.Vertical, 1.0)]
    [InlineData(ReadingMode.Vertical, 2.5)] // zoomed in, so that each line takes several steps
    public void Turning_the_phone_keeps_the_place_at_every_step(ReadingMode mode, double zoom)
    {
        foreach (var (w, h) in new[] { (412.0, 800.0), (800.0, 330.0) })
        {
            var r = Open(width: w, height: h);
            r.SetMode(mode);
            if (zoom != 1)
            {
                double before = r.Scale;
                r.ZoomTo(before * zoom, 0, 0);
                r.EndZoom(before);
                r.GoToPage(0);
            }
            int steps = 0;
            for (var last = (-1, -1, 0.0, 0.0); last != Place(r) && r.CurrentPage < 2; r.Move(+1), steps++)
            {
                last = Place(r);
                var seen = Seen(r);
                double x = mode == ReadingMode.Vertical ? seen.Right : seen.X;
                r.Resize(h, w);
                Assert.Equal(last.Item1, r.CurrentPage);
                Assert.NotNull(r.Step);
                var now = Seen(r);
                // Where reading had got to is still on the screen, and never above or before it.
                Assert.InRange(seen.Y, now.Y - 0.6, now.Bottom);
                // (At the left edge of the page the screen can't go as far as the line, so it says nothing.)
                if (mode == ReadingMode.Columns || seen.X > 0.01)
                    Assert.InRange(Math.Min(x, 542), now.X - 0.6, now.Right + 0.6); // 542: the first upright line
                r.Resize(w, h);
                Assert.Equal(last, Place(r));
            }
            Assert.True(steps >= 2);
        }
    }

    [Fact]
    public void Reading_on_after_turning_the_phone_moves_on_from_there()
    {
        var r = Open();
        r.SetMode(ReadingMode.Columns);
        r.Move(+1);
        r.Resize(800, 330);
        var turned = Seen(r);
        r.Move(+1);
        r.Move(+1);
        var further = Seen(r);
        Assert.True(further.Y > turned.Y || further.X > turned.X);
        r.Resize(412, 800);
        Assert.InRange(further.Y, Seen(r).Y - 0.6, Seen(r).Bottom);
    }

    [Fact]
    public void Turning_the_phone_after_scrolling_by_hand_skips_nothing()
    {
        var r = Open();
        r.SetMode(ReadingMode.Columns);
        r.ScrollTo(r.OffsetX, r.OffsetY + 260);
        var seen = Seen(r);
        r.Resize(800, 330);
        Assert.Equal(0, r.CurrentPage);
        Assert.InRange(seen.Y, Seen(r).Y - 0.6, Seen(r).Bottom);
    }

    [Fact]
    public void Wide_text_grows_when_the_phone_is_turned()
    {
        var r = Open();
        double before = r.Scale;
        r.Resize(800, 330);
        Assert.Equal(before * 800 / 412, r.Scale, 6);
    }

    [Fact]
    public void Turning_the_phone_keeps_the_page_when_scrolling()
    {
        var r = Open();
        r.GoToPage(3);
        r.Resize(800, 360);
        Assert.Equal(800 / PageWidth, r.Scale, 6);
        Assert.Equal(3, r.CurrentPage);
    }

    [Fact]
    public void Volume_steps_without_a_reading_mode_never_skip_anything()
    {
        foreach (var (w, h) in new[] { (412.0, 800.0), (800.0, 360.0) })
        {
            var r = Open(width: w, height: h);
            double last = -1;
            for (int i = 0; i < 60 && r.OffsetY != last; i++)
            {
                last = r.OffsetY;
                r.Move(+1);
                Assert.InRange(r.OffsetY - last, 0, h * 0.9 + 0.001);
            }
            Assert.Equal(r.MaxOffsetY, r.OffsetY, 6);
            for (int i = 0; i < 60; i++)
                r.Move(-1);
            Assert.Equal(0, r.OffsetY);
        }
    }

    [Fact]
    public void A_whole_page_that_fits_goes_to_the_top_of_the_next()
    {
        var r = Open();
        r.Move(+1);
        Assert.Equal(1, r.CurrentPage);
        Assert.Equal(r.BoxOf(1).Y - PageFlow.Gap, r.OffsetY, 6);
    }

    [Fact]
    public void Vertical_text_starts_at_the_right_and_moves_left()
    {
        var r = Open();
        r.SetMode(ReadingMode.Vertical);
        double x = r.OffsetX;
        Assert.True(r.Step!.Value.Count > 1);
        r.Move(+1);
        Assert.True(r.OffsetX < x);
    }

    [Fact]
    public void Pinching_vertical_text_goes_down_each_line()
    {
        var r = Open();
        r.SetMode(ReadingMode.Vertical);
        int whole = r.Step!.Value.Count;
        double before = r.Scale;
        r.ZoomTo(before * 1.6, 400, 100);
        r.EndZoom(before);
        Assert.Equal(ReadingMode.Vertical, r.Mode);
        Assert.Equal(before * 1.6, r.Scale, 3);
        Assert.True(r.Step!.Value.Count > whole);
        r.GoToPage(0);
        double y = r.OffsetY;
        r.Move(+1);
        Assert.True(r.OffsetY > y);
    }

    [Fact]
    public void Pinching_a_column_leaves_the_column_view()
    {
        var r = Open();
        r.SetMode(ReadingMode.Columns);
        double before = r.Scale;
        r.ZoomTo(before * 1.5, 200, 300);
        r.EndZoom(before);
        Assert.Equal(ReadingMode.Off, r.Mode);
        Assert.Equal(before * 1.5, r.Scale, 6);
    }

    [Fact]
    public void Pinching_keeps_the_point_between_the_fingers()
    {
        var r = Open();
        r.ZoomTo(r.Scale * 2, 200, 300);
        var box = r.BoxOf(0);
        double x = (r.OffsetX + 200 - box.X) / r.Scale, y = (r.OffsetY + 300 - box.Y) / r.Scale;
        r.ZoomTo(r.Scale * 1.7, 200, 300);
        box = r.BoxOf(0);
        Assert.Equal(x, (r.OffsetX + 200 - box.X) / r.Scale, 6);
        Assert.Equal(y, (r.OffsetY + 300 - box.Y) / r.Scale, 6);
    }

    [Fact]
    public void Nothing_moves_past_the_ends()
    {
        var r = Open(pages: 2);
        r.ScrollTo(-50, -50);
        Assert.Equal((0.0, 0.0), (r.OffsetX, r.OffsetY));
        r.ScrollTo(1e6, 1e6);
        Assert.Equal(r.MaxOffsetY, r.OffsetY);
        r.GoToPage(99);
        Assert.Equal(1, r.CurrentPage);
    }

    [Fact]
    public async Task Quick_taps_are_all_counted()
    {
        async Task<PageReading> Slow(int page, ReadingMode mode, int columns, double width, double height, double zoom)
        {
            await Task.Yield();
            return await Look(page, mode, columns, width, height, zoom);
        }
        var fast = Open();
        var slow = Open(look: Slow);
        foreach (var r in new[] { fast, slow })
        {
            r.SetMode(ReadingMode.Columns);
            for (int i = 0; i < 7; i++)
                r.Move(+1);
            await r.Navigation;
        }
        Assert.Equal(Place(fast), Place(slow));
    }

    [Fact]
    public async Task An_unreadable_page_is_reported_and_the_place_kept()
    {
        var r = Open(look: (page, m, c, w, h, z) => page == 1 ? throw new InvalidOperationException("bad page") : Look(page, m, c, w, h, z));
        Exception? failed = null;
        r.Failed += ex => failed = ex;
        r.SetMode(ReadingMode.Columns);
        r.GoToPage(1);
        await r.Navigation;
        Assert.Equal("bad page", failed?.Message);
        Assert.Equal(0, r.CurrentPage);
    }
}
