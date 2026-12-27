using PdfPrint.Core.Reading;

namespace PdfPrint.Core.Tests;

public class ReadingTests
{
    private const int W = 595, H = 842;

    /// <summary>A page at one pixel per point, drawn from boxes.</summary>
    private sealed class Drawing(double scale = 1, int W = ReadingTests.W, int H = ReadingTests.H)
    {
        private readonly bool[] _ink = new bool[(int)(W * scale) * (int)(H * scale)];

        public Drawing Box(double x, double y, double w, double h)
        {
            int width = (int)(W * scale);
            for (int yy = (int)(y * scale); yy < (int)((y + h) * scale); yy++)
                for (int xx = (int)(x * scale); xx < (int)((x + w) * scale); xx++)
                    _ink[yy * width + xx] = true;
            return this;
        }

        /// <summary>Lines of text: 8 points high, every 12 points, with a short one now and then.</summary>
        public Drawing Text(double x, double y, double w, double h)
        {
            int n = 0;
            for (double yy = y; yy + 8 <= y + h; yy += 12)
                Box(x, yy, ++n % 6 == 0 ? w / 2 : w, 8);
            return this;
        }

        /// <summary>Upright lines, 9 points wide, every 17 points from the right, made of separate characters.</summary>
        public Drawing Upright(double x, double y, double w, double h)
        {
            for (double xx = x + w - 9; xx >= x; xx -= 17)
                for (double yy = y; yy + 9 <= y + h; yy += 10.5)
                    Box(xx, yy, 9, 9);
            return this;
        }

        public PageInk Ink => new((int)(W * scale), (int)(H * scale), scale, _ink);
    }

    [Fact]
    public void Finds_two_columns_in_reading_order()
    {
        var blocks = ColumnFinder.Find(new Drawing().Text(50, 60, 240, 700).Text(306, 60, 240, 700).Ink);
        Assert.Equal(2, blocks.Count);
        Assert.All(blocks, b => Assert.True(b.IsColumn));
        Assert.Equal(50, blocks[0].Box.X, 0);
        Assert.Equal(306, blocks[1].Box.X, 0);
        Assert.Equal(240, blocks[1].Box.Width, 0);
    }

    [Fact]
    public void Three_columns_with_a_thin_rule_in_a_gutter()
    {
        var page = new Drawing().Text(50, 60, 150, 700).Text(222, 60, 150, 700).Text(394, 60, 150, 700).Box(210, 60, 1, 700);
        Assert.Equal(3, ColumnFinder.Find(page.Ink).Count(b => b.IsColumn));
    }

    [Fact]
    public void Title_and_picture_across_the_page_are_read_in_place()
    {
        var page = new Drawing()
            .Box(150, 60, 300, 20)                                         // title
            .Text(50, 110, 240, 240).Text(306, 110, 240, 240)
            .Box(80, 390, 435, 150)                                        // picture
            .Text(50, 580, 240, 200).Text(306, 580, 240, 200)
            .Box(290, 815, 10, 8);                                         // page number
        var blocks = ColumnFinder.Find(page.Ink);
        Assert.Equal([false, true, true, false, true, true], blocks.Select(b => b.IsColumn));
        Assert.Equal(blocks.Select(b => b.Box.Y).Order(), blocks.Select(b => b.Box.Y));
        Assert.True(blocks[^1].Box.Bottom < 800, "the page number is left out");
    }

    [Fact]
    public void Single_column_and_table_are_not_split()
    {
        Assert.DoesNotContain(ColumnFinder.Find(new Drawing().Text(60, 60, 475, 700).Ink), b => b.IsColumn);

        var table = new Drawing();
        for (int row = 0; row < 30; row++)
            foreach (var (x, w) in new[] { (60, 60), (220, 35), (330, 25), (450, 30) })
                table.Box(x, 80 + row * 18, w, 8);
        Assert.DoesNotContain(ColumnFinder.Find(table.Ink), b => b.IsColumn);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(306)]
    public void A_lone_column_is_zoomed_and_the_empty_one_skipped(int left)
    {
        var page = new Drawing().Text(left, 60, 240, 400).Box(290, 815, 10, 8);
        var dirt = new Random(5);
        for (int i = 0; i < 60; i++)
            page.Box(dirt.Next(5, W - 8), dirt.Next(5, H - 8), 3, 3);

        var only = Assert.Single(ColumnFinder.Find(page.Ink));
        Assert.True(only.IsColumn);
        Assert.InRange(only.Box.X, left - 12, left + 1);
        Assert.InRange(only.Box.Right, left + 239, left + 252);
        Assert.InRange(only.Box.Bottom, 440, 480);

        // Chosen by hand, the column is the same.
        only = Assert.Single(ColumnFinder.SplitEvenly(new Drawing().Text(left, 60, 240, 400).Ink, 2));
        Assert.Equal(left, only.Box.X, 0);
        Assert.Equal(240, only.Box.Width, 0);
    }

    [Fact]
    public void Landscape_table_or_plain_landscape_text_is_not_a_spread()
    {
        var table = new Drawing(1, H, W);
        for (int row = 0; row < 25; row++)
            foreach (int x in new[] { 60, 180, 300, 460, 580, 700 })
                table.Box(x, 60 + row * 18, 45, 8);
        Assert.DoesNotContain(ColumnFinder.Find(table.Ink), b => b.IsColumn);
        Assert.DoesNotContain(ColumnFinder.Find(new Drawing(1, H, W).Text(60, 60, 720, 450).Ink), b => b.IsColumn);
    }

    [Fact]
    public void Blank_page_has_no_blocks()
    {
        Assert.Empty(ColumnFinder.Find(new Drawing().Ink));
        Assert.Empty(ColumnFinder.SplitEvenly(new Drawing().Ink, 2));
        Assert.Null(VerticalTextFinder.Layout(new Drawing().Ink));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Chosen_number_of_columns_is_used(int count)
    {
        var blocks = ColumnFinder.SplitEvenly(new Drawing().Text(50, 60, 235, 700).Text(306, 60, 240, 700).Ink, count);
        Assert.Equal(count, blocks.Count);
        if (count == 2) // cut in the gutter, not in a word
            Assert.InRange(blocks[1].Box.X, 285, 306);
    }

    [Fact]
    public void Tells_vertical_text_from_horizontal_by_its_look()
    {
        var upright = new Drawing(2).Upright(55, 60, 485, 700).Ink;
        var level = new Drawing(2).Text(55, 60, 485, 700).Ink;
        Assert.Equal(TextDirection.Vertical, VerticalTextFinder.Direction(default, upright));
        Assert.Equal(TextDirection.Horizontal, VerticalTextFinder.Direction(default, level));
        Assert.Equal(TextDirection.Unsure, VerticalTextFinder.Direction(default, new Drawing(2).Ink));
        // The PDF's own characters win over the look of the page.
        Assert.Equal(TextDirection.Horizontal, VerticalTextFinder.Direction(new DirectionVotes(2, 200), upright));
        Assert.Equal(TextDirection.Mixed, VerticalTextFinder.Direction(new DirectionVotes(100, 100), upright));
    }

    [Fact]
    public void Finds_tiers_and_lines_from_right_to_left_with_furigana()
    {
        var page = new Drawing(2).Upright(55, 60, 485, 300).Upright(55, 420, 485, 300);
        page.Box(540.5, 100, 4, 20); // furigana beside the first line
        var layout = VerticalTextFinder.Layout(page.Ink)!;
        Assert.Equal(2, layout.Tiers.Count);
        Assert.All(layout.Tiers, t => Assert.Equal(29, t.Lines.Count));
        Assert.Equal(544.5, layout.Tiers[0].Lines[0].Right, 0);
        Assert.Equal(layout.Tiers[0].Lines.Select(l => l.Right).OrderDescending(), layout.Tiers[0].Lines.Select(l => l.Right));
    }

    [Fact]
    public void Page_down_ends_at_the_foot_of_a_column_then_starts_the_next()
    {
        ReadingBlock[] blocks = [new(new PageBox(50, 60, 240, 700), true), new(new PageBox(306, 60, 240, 700), true)];
        var stops = ReadingStops.ForBlocks(blocks, W, H, viewWidth: 1008, viewHeight: 800); // 4 units per point, 200 points high
        double scale = 1008 / 252.0;
        Assert.All(stops, s => Assert.Equal(scale, s.Scale, 6));

        var first = stops.Where(s => s.X < 100).ToList();
        Assert.Equal(stops.Count, 2 * first.Count);
        Assert.Equal(54, first[0].Y, 6);
        Assert.Equal(766, first[^1].Y + 200, 6); // foot of the column plus the margin
        for (int i = 1; i < first.Count; i++)
            Assert.InRange(first[i].Y - first[i - 1].Y, 1, 200 - 10); // always some overlap
        Assert.Equal(54, stops[first.Count].Y, 6);
        Assert.Equal(300, stops[first.Count].X, 6);
    }

    [Fact]
    public void A_short_page_is_one_stop()
    {
        Assert.Single(ReadingStops.ForWholePage(600, 300, 1200, 800));
        Assert.Single(ReadingStops.ForBlocks([], 600, 300, 1200, 800));
    }

    [Theory]
    [InlineData(700, 900)]
    [InlineData(1500, 900)]
    [InlineData(400, 300)]
    public void Vertical_steps_show_every_line_whole_and_in_order(double viewWidth, double viewHeight)
    {
        var layout = VerticalTextFinder.Layout(new Drawing(2).Upright(55, 60, 485, 300).Upright(55, 420, 485, 300).Ink)!;
        var stops = ReadingStops.ForVertical(layout, W, viewWidth, viewHeight, zoom: 1);
        var tier = layout.Tiers[0];
        int seen = 0;
        foreach (var stop in stops.Take(stops.Count / 2))
        {
            double left = stop.X, right = stop.X + viewWidth / stop.Scale;
            Assert.True(stop.Y <= tier.Box.Y && stop.Y + viewHeight / stop.Scale >= tier.Box.Bottom - 0.01, "whole lines fit");
            Assert.True(tier.Lines[seen].Right <= right && tier.Lines[seen].Left >= left, "the next unread line is in view");
            while (seen < tier.Lines.Count && tier.Lines[seen].Left >= left)
                seen++;
        }
        Assert.Equal(tier.Lines.Count, seen);
    }

    [Fact]
    public void Zoomed_vertical_text_goes_down_each_line_before_moving_left()
    {
        var layout = VerticalTextFinder.Layout(new Drawing(2).Upright(55, 60, 485, 700).Ink)!;
        var stops = ReadingStops.ForVertical(layout, W, 1500, 900, zoom: 1.6);
        int lines = layout.Tiers[0].Lines.Count;
        Assert.Equal(2 * lines, stops.Count); // the presses can be counted from the lines
        Assert.Equal(stops[0].X, stops[1].X, 6);
        Assert.True(stops[1].Y > stops[0].Y);
        Assert.Equal(stops[0].Y, stops[2].Y, 6);
        Assert.True(stops[2].X < stops[0].X);
        Assert.Equal(layout.Tiers[0].Box.Bottom + ReadingStops.Margin, stops[1].Y + 900 / stops[1].Scale, 3);
    }

    [Fact]
    public void Page_flow_places_and_finds_pages()
    {
        var flow = new PageFlow([(600, 800), (800, 600), (600, 800)]);
        Assert.Equal(1600, flow.ContentWidth(2));
        Assert.Equal(4400 + 4 * PageFlow.Gap, flow.ContentHeight(2));
        for (int i = 0; i < 3; i++)
        {
            var box = flow.PageAt(i, 2, 1000);
            Assert.Equal(1600, box.X * 2 + box.Width, 6); // centred
            Assert.Equal(i, flow.IndexAt(box.Y, 2));
            Assert.Equal(i, flow.IndexAt(box.Bottom + 1, 2));
        }
        Assert.Equal(0, flow.IndexAt(0, 2));
        Assert.Equal(2, flow.IndexAt(1e9, 2));
        Assert.Equal((2000 - 1200) / 2.0, flow.PageAt(0, 2, 2000).X, 6);
    }
}
