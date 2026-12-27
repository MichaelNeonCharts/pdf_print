using PdfPrint.Core.Layout;

namespace PdfPrint.Core.Tests;

public class LayoutTests
{
    // A3 landscape at 600 dpi with 4 mm-ish hard margins (≈ 100 px).
    private static readonly DeviceGeometry A3Landscape = new(600, 600, 9921, 7016, 100, 100, 9721, 6816);
    private static readonly DeviceGeometry A4Portrait = new(600, 600, 4961, 7016, 100, 100, 4761, 6816);

    [Fact]
    public void Booklet_slots_are_two_portrait_halves_inset_by_margin()
    {
        var slots = PageLayout.Slots(A3Landscape, 2);
        Assert.Equal(2, slots.Count);
        Assert.Equal(100, slots[0].X, 3);
        Assert.Equal(9921 / 2.0 + 100, slots[1].X, 3);
        Assert.All(slots, s => Assert.True(s.Height > s.Width));
        Assert.True(slots[0].Right <= slots[1].X);
        Assert.True(slots[1].Right <= A3Landscape.PhysicalWidth - 100 + 0.001);
    }

    [Fact]
    public void A4_page_fits_inside_slot_and_is_centred()
    {
        var slot = PageLayout.Slots(A4Portrait, 1)[0];
        var p = PageLayout.Fit(595.28, 841.89, slot, 600, 600, actualSize: false);

        Assert.Equal(0, p.Rotation);
        Assert.True(p.Target.X >= slot.X - 0.001 && p.Target.Right <= slot.Right + 0.001);
        Assert.True(p.Target.Y >= slot.Y - 0.001 && p.Target.Bottom <= slot.Bottom + 0.001);
        Assert.Equal(slot.X + slot.Width / 2, p.Target.X + p.Target.Width / 2, 3);
        Assert.Equal(slot.Y + slot.Height / 2, p.Target.Y + p.Target.Height / 2, 3);
        // Aspect ratio preserved.
        Assert.Equal(595.28 / 841.89, p.Target.Width / p.Target.Height, 3);
    }

    [Fact]
    public void Landscape_page_is_rotated_into_portrait_slot()
    {
        var slot = PageLayout.Slots(A4Portrait, 1)[0];
        var p = PageLayout.Fit(841.89, 595.28, slot, 600, 600, actualSize: false);
        Assert.Equal(3, p.Rotation); // anticlockwise: top of page to the left edge
        Assert.True(p.Target.Height > p.Target.Width);
    }

    [Fact]
    public void Actual_size_keeps_100_percent()
    {
        var slot = PageLayout.Slots(A4Portrait, 1)[0];
        var p = PageLayout.Fit(595.28, 841.89, slot, 600, 600, actualSize: true);
        Assert.Equal(595.28 / 72 * 600, p.Target.Width, 1);
    }

    [Theory]
    [InlineData(419.53, 595.28, true)]  // A5
    [InlineData(595.28, 419.53, true)]  // A5 on its side
    [InlineData(595.28, 841.89, false)] // A4
    public void Only_pages_up_to_a5_fit_an_a4_booklet_at_full_size(double w, double h, bool fits)
    {
        var a4Landscape = new DeviceGeometry(600, 600, 7016, 4961, 100, 100, 6816, 4761);
        Assert.Equal(fits, PageLayout.FitsSlotAtFullSize(w, h, a4Landscape, 2));
    }

    [Fact]
    public void Small_page_scales_up()
    {
        var slot = PageLayout.Slots(A4Portrait, 1)[0];
        var a5 = PageLayout.Fit(419.53, 595.28, slot, 600, 600, actualSize: false);
        Assert.True(a5.Target.Width > 419.53 / 72 * 600);
    }

    [Fact]
    public void Rotate180_mirrors_position_and_adds_half_turn()
    {
        var p = new Placement(new Rect(100, 200, 300, 400), 1);
        var r = PageLayout.Rotate180(p, 1000, 2000);
        Assert.Equal(new Rect(600, 1400, 300, 400), r.Target);
        Assert.Equal(3, r.Rotation);
    }
}
