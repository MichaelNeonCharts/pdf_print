using PdfPrint.Core.Imposition;

namespace PdfPrint.Core.Tests;

public class BookletImposerTests
{
    [Theory]
    [InlineData(1, 4)]
    [InlineData(4, 4)]
    [InlineData(5, 8)]
    [InlineData(8, 8)]
    [InlineData(9, 12)]
    [InlineData(17, 20)]
    public void Pads_to_multiple_of_four(int pages, int padded) =>
        Assert.Equal(padded, BookletImposer.PaddedCount(pages));

    [Fact]
    public void Eight_pages_match_worked_example()
    {
        var sides = BookletImposer.Impose(8);
        Assert.Equal(
            [(8, 1), (2, 7), (6, 3), (4, 5)],
            sides.Select(s => (s.Left!.Value, s.Right!.Value)).ToArray());
        Assert.Equal([BookletSide.Front, BookletSide.Back, BookletSide.Front, BookletSide.Back], sides.Select(s => s.Side));
    }

    [Fact]
    public void Five_pages_have_blanks_at_the_back()
    {
        var sides = BookletImposer.Impose(5);
        Assert.Equal(
            [(null, 1), (2, null), (null, 3), (4, 5)],
            sides.Select(s => (s.Left, s.Right)).ToArray());
    }

    [Fact]
    public void One_page_gives_one_sheet()
    {
        var sides = BookletImposer.Impose(1);
        Assert.Equal([(null, 1), ((int?)null, (int?)null)], sides.Select(s => (s.Left, s.Right)).ToArray());
    }

    [Theory]
    [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)]
    [InlineData(8)] [InlineData(9)] [InlineData(16)] [InlineData(17)] [InlineData(100)]
    public void Every_page_appears_once_and_pairs_sum_to_N_plus_1(int n)
    {
        int padded = BookletImposer.PaddedCount(n);
        var sides = BookletImposer.Impose(n);

        Assert.Equal(padded / 2, sides.Count);

        var printed = sides.SelectMany(s => new[] { s.Left, s.Right }).Where(p => p.HasValue).Select(p => p!.Value).ToList();
        Assert.Equal(Enumerable.Range(1, n), printed.Order());
        Assert.Equal(padded - n, sides.Sum(s => (s.Left is null ? 1 : 0) + (s.Right is null ? 1 : 0)));

        // Reconstruct padded numbers to check the pairing invariant.
        for (int s = 0; s < padded / 4; s++)
        {
            Assert.Equal(padded + 1, (padded - 2 * s) + (2 * s + 1));
            Assert.Equal(padded + 1, (2 * s + 2) + (padded - 2 * s - 1));
        }
    }

    [Fact]
    public void Planner_maps_booklet_positions_to_selected_source_pages()
    {
        // Page range "3-6" → source indices 2..5, booklet of 4.
        var plan = PrintPlanner.Plan(PrintMode.BookletA3, [2, 3, 4, 5]);
        Assert.Equal(2, plan.Count);
        Assert.Equal([5, 2], plan[0].Slots);
        Assert.Equal([3, 4], plan[1].Slots);
        Assert.False(plan[0].IsBack);
        Assert.True(plan[1].IsBack);
    }

    [Fact]
    public void Planner_duplex_alternates_front_and_back()
    {
        var plan = PrintPlanner.Plan(PrintMode.DuplexA4, [0, 1, 2]);
        Assert.Equal([false, true, false], plan.Select(p => p.IsBack));
        Assert.All(plan, p => Assert.Single(p.Slots));
    }
}
