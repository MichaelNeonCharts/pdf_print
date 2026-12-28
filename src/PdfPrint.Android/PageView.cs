using System.Runtime.InteropServices;
using Android.Content;
using Android.Graphics;
using Android.Runtime;
using Android.Util;
using Android.Views;
using Android.Widget;
using PdfPrint.Core.Pdf;
using PdfPrint.Core.Reading;

namespace PdfPrint.Droid;

/// <summary>
/// Draws the pages at the position that <see cref="Reader"/> holds, and turns touches into moves. Only the
/// part of a page on or near the screen is rendered, in the background. A small picture of each page fills
/// in until the sharp one is ready.
/// </summary>
[Register("pdfprint.viewer.PageView")]
public sealed class PageView : View
{
    private const string LogTag = "PdfView";
    private const int PreviewWidth = 360; // pixels

    /// <summary>A rendered part of a page. All values are pixels.</summary>
    private sealed record Part(Bitmap Image, int PageWidth, int PageHeight, Rect Area);

    private readonly record struct Need(int Page, int PageWidth, int PageHeight, Box Visible, Box Area);

    private readonly record struct Box(int Left, int Top, int Right, int Bottom)
    {
        public int Width => Right - Left;
        public int Height => Bottom - Top;
        public bool Contains(Box b) => Left <= b.Left && Top <= b.Top && Right >= b.Right && Bottom >= b.Bottom;
    }

    private readonly Dictionary<int, Part> _parts = [];
    private readonly Dictionary<int, Bitmap> _previews = [];
    private readonly HashSet<int> _broken = [];
    private readonly Paint _paper = new() { Color = Color.White };
    private readonly Paint _picture = new() { FilterBitmap = true };
    private readonly RectF _target = new();
    private readonly double _density;
    private readonly OverScroller _scroller;
    private readonly GestureDetector _gestures;
    private readonly ScaleGestureDetector _pinch;
    private readonly Reader _reader;
    private PdfDocument? _pdf;
    private bool _rendering;
    private double _scaleBefore;
    private bool _pinched; // the fingers of a pinch are still on the screen

    public PageView(Context context, Reader reader) : base(context)
    {
        _reader = reader;
        _density = Resources!.DisplayMetrics!.Density;
        _scroller = new OverScroller(context);
        var touches = new Touches(this);
        _gestures = new GestureDetector(context, touches);
        _pinch = new ScaleGestureDetector(context, touches) { QuickScaleEnabled = false };
        SetBackgroundColor(Color.Rgb(0xD8, 0xD8, 0xD8));
        Focusable = true;
        reader.Changed += OnReaderChanged;
    }

    /// <summary>A tap in a reading mode: +1 for on, -1 for back.</summary>
    public event Action<int>? Tapped;

    /// <summary>True once everything on the screen is drawn at the right sharpness.</summary>
    public bool IsUpToDate => !_rendering && !Needs().Any(IsMissing);

    public void Show(PdfDocument pdf)
    {
        _pdf = pdf;
        _reader.Show(new PageFlow(Enumerable.Range(0, pdf.PageCount).Select(pdf.PageSize)));
    }

    /// <summary>Forgets the PDF and frees its pictures. The caller closes the PDF.</summary>
    public void Clear()
    {
        _pdf = null;
        _reader.Changed -= OnReaderChanged;
        _scroller.ForceFinished(true);
        foreach (int page in _parts.Keys.ToList())
            DropPart(page);
        foreach (int page in _previews.Keys.ToList())
            DropPreview(page);
    }

    private void OnReaderChanged()
    {
        PostInvalidateOnAnimation();
        RenderMissing();
    }

    protected override void OnSizeChanged(int w, int h, int oldw, int oldh)
    {
        base.OnSizeChanged(w, h, oldw, oldh);
        _scroller.ForceFinished(true);
        _reader.Resize(w / _density, h / _density);
    }

    // ---- Drawing ----------------------------------------------------------

    protected override void OnDraw(Canvas canvas)
    {
        base.OnDraw(canvas);
        foreach (int page in PagesBetween(_reader.OffsetY, _reader.OffsetY + _reader.Height))
        {
            var box = _reader.BoxOf(page);
            // Start pages on whole pixels, or the text turns soft.
            float left = MathF.Round((float)((box.X - _reader.OffsetX) * _density)), top = MathF.Round((float)((box.Y - _reader.OffsetY) * _density));
            int width = PixelSize(box.Width), height = PixelSize(box.Height);
            canvas.DrawRect(left, top, left + width, top + height, _paper);

            _parts.TryGetValue(page, out var part);
            if (_previews.TryGetValue(page, out var preview) && (part is null || part.PageWidth != width || !Covers(part, page)))
            {
                _target.Set(left, top, left + width, top + height);
                canvas.DrawBitmap(preview, null, _target, _picture);
            }
            if (part is null)
                continue;
            // While a sharper one is on its way, the old part is stretched to the new zoom.
            float sx = width / (float)part.PageWidth, sy = height / (float)part.PageHeight;
            _target.Set(left + part.Area.Left * sx, top + part.Area.Top * sy, left + part.Area.Right * sx, top + part.Area.Bottom * sy);
            canvas.DrawBitmap(part.Image, null, _target, _picture);
        }
    }

    private bool Covers(Part part, int page)
    {
        var visible = AreaOf(page, 0);
        return new Box(part.Area.Left, part.Area.Top, part.Area.Right, part.Area.Bottom).Contains(visible);
    }

    private int PixelSize(double size) => Math.Max(1, (int)Math.Round(size * _density));

    private IEnumerable<int> PagesBetween(double top, double bottom)
    {
        if (_reader.Flow.Count == 0 || _reader.Width <= 0 || _reader.Height <= 0)
            yield break;
        for (int page = _reader.Flow.IndexAt(top, _reader.Scale); page < _reader.Flow.Count && _reader.BoxOf(page).Y < bottom; page++)
            if (_reader.BoxOf(page).Bottom > top)
                yield return page;
    }

    /// <summary>The part of a page on the screen, in the page's pixels, with some more above and below.</summary>
    private Box AreaOf(int page, double extra)
    {
        var box = _reader.BoxOf(page);
        int width = PixelSize(box.Width), height = PixelSize(box.Height);
        int X(double x) => (int)Math.Clamp((x - box.X) * _density, 0, width);
        int Y(double y) => (int)Math.Clamp((y - box.Y) * _density, 0, height);
        return new Box(X(_reader.OffsetX), Y(_reader.OffsetY - extra),
            Math.Min(width, X(_reader.OffsetX + _reader.Width) + 1), Math.Min(height, Y(_reader.OffsetY + _reader.Height + extra) + 1));
    }

    /// <summary>What should be rendered: the parts of pages on the screen, and some above and below.</summary>
    private List<Need> Needs()
    {
        double extra = _reader.Height / 3;
        var needs = new List<Need>();
        foreach (int page in PagesBetween(_reader.OffsetY - extra, _reader.OffsetY + _reader.Height + extra))
        {
            var box = _reader.BoxOf(page);
            var area = AreaOf(page, extra);
            if (area.Width > 0 && area.Height > 0)
                needs.Add(new Need(page, PixelSize(box.Width), PixelSize(box.Height), AreaOf(page, 0), area));
        }
        // What's on the screen comes first.
        return needs.OrderByDescending(n => (long)n.Visible.Width * n.Visible.Height).ToList();
    }

    private bool IsMissing(Need need)
    {
        if (_broken.Contains(need.Page))
            return false;
        if (!_parts.TryGetValue(need.Page, out var part) || part.PageWidth != need.PageWidth || part.PageHeight != need.PageHeight)
            return true;
        return need.Visible is { Width: > 0, Height: > 0 } &&
               !new Box(part.Area.Left, part.Area.Top, part.Area.Right, part.Area.Bottom).Contains(need.Visible);
    }

    /// <summary>Renders one picture at a time until the screen is up to date, always for the newest position.</summary>
    private async void RenderMissing()
    {
        if (_rendering)
            return;
        _rendering = true;
        try
        {
            while (_pdf is { } pdf)
            {
                var needs = Needs();
                foreach (int page in _parts.Keys.Where(p => needs.All(n => n.Page != p)).ToList())
                    DropPart(page);
                int current = _reader.CurrentPage;
                foreach (int page in _previews.Keys.Where(p => Math.Abs(p - current) > 6 && needs.All(n => n.Page != p)).ToList())
                    DropPreview(page);

                // The small pictures of these pages come first, so that a quick swipe doesn't show blank paper.
                Need need;
                bool small = false;
                int next = needs.FindIndex(n => !_previews.ContainsKey(n.Page) && !_broken.Contains(n.Page));
                if (next >= 0)
                {
                    small = true;
                    var (w, h) = pdf.PageSize(needs[next].Page);
                    int height = Math.Clamp((int)Math.Round(PreviewWidth * h / w), 1, 4 * PreviewWidth);
                    need = new Need(needs[next].Page, PreviewWidth, height, default, new Box(0, 0, PreviewWidth, height));
                }
                else
                {
                    // Not in the middle of a pinch: each picture would be out of date at once.
                    next = _pinch.IsInProgress ? -1 : needs.FindIndex(IsMissing);
                    if (next < 0)
                        break;
                    need = needs[next];
                }

                Bitmap? image = null;
                try
                {
                    image = await Task.Run(() => Render(pdf, need));
                }
                catch (ObjectDisposedException)
                {
                    break; // the PDF was closed
                }
                catch (Exception ex)
                {
                    Log.Error(LogTag, $"Couldn't draw page {need.Page + 1}: {ex}");
                    _broken.Add(need.Page);
                }

                if (image is null)
                    continue;
                if (!ReferenceEquals(pdf, _pdf))
                {
                    Free(image);
                    break;
                }
                if (small)
                {
                    _previews[need.Page] = image;
                }
                else
                {
                    DropPart(need.Page);
                    _parts[need.Page] = new Part(image, need.PageWidth, need.PageHeight,
                        new Rect(need.Area.Left, need.Area.Top, need.Area.Right, need.Area.Bottom));
                }
                Invalidate();
            }
        }
        finally
        {
            _rendering = false;
        }
    }

    private void DropPart(int page)
    {
        if (_parts.Remove(page, out var part))
            Free(part.Image);
    }

    private void DropPreview(int page)
    {
        if (_previews.Remove(page, out var preview))
            Free(preview);
    }

    /// <summary>Gives the memory back at once. Both garbage collectors would take their time over it.</summary>
    private static void Free(Bitmap image)
    {
        image.Recycle();
        image.Dispose();
    }

    private static Bitmap Render(PdfDocument pdf, Need need)
    {
        var a = need.Area;
        var image = pdf.RenderPart(need.Page, need.PageWidth, need.PageHeight, a.Left, a.Top, a.Width, a.Height);
        var bitmap = Bitmap.CreateBitmap(image.Width, image.Height, Bitmap.Config.Argb8888!)!;
        if (AndroidBitmap_getInfo(JNIEnv.Handle, bitmap.Handle, out var info) != 0 ||
            AndroidBitmap_lockPixels(JNIEnv.Handle, bitmap.Handle, out nint pixels) != 0)
            throw new InvalidOperationException("Couldn't write to a bitmap.");
        try
        {
            CopySwapped(image, pixels, (int)info.Stride);
        }
        finally
        {
            _ = AndroidBitmap_unlockPixels(JNIEnv.Handle, bitmap.Handle);
        }
        return bitmap;
    }

    /// <summary>PDFium writes blue, green, red; Android wants red, green, blue.</summary>
    private static unsafe void CopySwapped(PageImage image, nint target, int stride)
    {
        fixed (byte* start = image.Pixels)
        {
            for (int y = 0; y < image.Height; y++)
            {
                var from = (uint*)(start + (long)y * image.Stride);
                var to = (uint*)((byte*)target + (long)y * stride);
                for (int x = 0; x < image.Width; x++)
                {
                    uint p = from[x];
                    to[x] = 0xFF000000 | (p & 0x0000FF00) | ((p & 0xFF) << 16) | ((p >> 16) & 0xFF);
                }
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public uint Width, Height, Stride;
        public int Format;
        public uint Flags;
    }

    [DllImport("jnigraphics")] private static extern int AndroidBitmap_getInfo(nint env, nint bitmap, out BitmapInfo info);
    [DllImport("jnigraphics")] private static extern int AndroidBitmap_lockPixels(nint env, nint bitmap, out nint pixels);
    [DllImport("jnigraphics")] private static extern int AndroidBitmap_unlockPixels(nint env, nint bitmap);

    // ---- Touch ------------------------------------------------------------

    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e is null || _pdf is null)
            return false;
        if (e.ActionMasked == MotionEventActions.Down)
            _pinched = false;
        _pinch.OnTouchEvent(e);
        // The finger that stays down after a pinch must not count as a tap or a swipe.
        if (!_pinched || e.ActionMasked is MotionEventActions.Cancel)
            _gestures.OnTouchEvent(e);
        return true;
    }

    public override void ComputeScroll()
    {
        if (!_scroller.ComputeScrollOffset())
            return;
        _reader.ScrollTo(_scroller.CurrX / _density, _scroller.CurrY / _density);
        PostInvalidateOnAnimation();
    }

    private sealed class Touches(PageView view) : GestureDetector.SimpleOnGestureListener, ScaleGestureDetector.IOnScaleGestureListener
    {
        public override bool OnDown(MotionEvent e)
        {
            view._scroller.ForceFinished(true);
            return true;
        }

        public override bool OnSingleTapUp(MotionEvent e)
        {
            if (view._reader.Mode == ReadingMode.Off)
                return false;
            view.PlaySoundEffect(SoundEffects.Click);
            view.Tapped?.Invoke(e.GetY() < view.Height / 3f ? -1 : +1);
            return true;
        }

        public override bool OnScroll(MotionEvent? e1, MotionEvent e2, float distanceX, float distanceY)
        {
            view._reader.ScrollTo(view._reader.OffsetX + distanceX / view._density, view._reader.OffsetY + distanceY / view._density);
            return true;
        }

        public override bool OnFling(MotionEvent? e1, MotionEvent e2, float velocityX, float velocityY)
        {
            var (r, d) = (view._reader, view._density);
            // A swipe that's nearly straight stays straight.
            if (Math.Abs(velocityX) < Math.Abs(velocityY) / 2)
                velocityX = 0;
            view._scroller.Fling((int)(r.OffsetX * d), (int)(r.OffsetY * d), (int)-velocityX, (int)-velocityY,
                0, (int)(r.MaxOffsetX * d), 0, (int)(r.MaxOffsetY * d));
            view.PostInvalidateOnAnimation();
            return true;
        }

        public bool OnScaleBegin(ScaleGestureDetector detector)
        {
            view._pinched = true;
            view._scroller.ForceFinished(true);
            view._scaleBefore = view._reader.Scale;
            return true;
        }

        public bool OnScale(ScaleGestureDetector detector)
        {
            view._reader.ZoomTo(view._reader.Scale * detector.ScaleFactor, detector.FocusX / view._density, detector.FocusY / view._density);
            return true;
        }

        public void OnScaleEnd(ScaleGestureDetector detector)
        {
            view._reader.EndZoom(view._scaleBefore);
            // The detector still counts as busy until this returns.
            view.Post(view.RenderMissing);
        }
    }
}
