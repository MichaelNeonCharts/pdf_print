using PdfPrint.Core.Reading;

namespace PdfPrint.Droid;

/// <summary>
/// Which part of the document is on the screen, and how it moves. The counterpart of the Windows app's
/// ViewerWindow and PageCanvas, without anything from Android in it, so that it can be tested anywhere.
/// Sizes and positions are in dp. Call it from one thread only.
/// </summary>
/// <param name="look">Finds the stops of a page: page, mode, columns (0 = find them), width, height, vertical zoom.</param>
public sealed class Reader(Func<int, ReadingMode, int, double, double, double, Task<PageReading>> look)
{
    private const double LargestScale = 14;   // dp per point: a 10-point letter is then 140 dp high

    private bool _fitWidth = true;
    private double _verticalZoom = 1;          // 1 = whole lines fit the screen's height
    private int _page, _stop;
    private PageReading? _reading;
    private double _stopWidth;                 // the screen's width when the stop was shown
    private bool _atStop;                      // false after scrolling by hand
    private (double X, double Y) _place;       // where reading starts at the last step that the user took, in points
    private bool _moving;

    public PageFlow Flow { get; private set; } = new([]);
    public double Width { get; private set; }
    public double Height { get; private set; }
    public double Scale { get; private set; } = 1;
    public double OffsetX { get; private set; }
    public double OffsetY { get; private set; }
    public double MaxOffsetX => Math.Max(0, Flow.ContentWidth(Scale) - Width);
    public double MaxOffsetY => Math.Max(0, Flow.ContentHeight(Scale) - Height);

    public ReadingMode Mode { get; private set; }
    public int Columns { get; private set; }

    /// <summary>False when a reading mode is on but the page is shown at full width, because nothing was found on it.</summary>
    public bool Found => Mode == ReadingMode.Off || _reading is null || _reading.Found;

    /// <summary>The step on this page and the number of steps, or null when the page is moved by hand.</summary>
    public (int Index, int Count)? Step => Mode != ReadingMode.Off && _atStop && _reading is { } r ? (_stop, r.Stops.Count) : null;

    /// <summary>Raised when the view, the mode or the step changes.</summary>
    public event Action? Changed;

    /// <summary>Raised when a page couldn't be read while turning to it.</summary>
    public event Action<Exception>? Failed;

    /// <summary>Completes when the last tap or key press has taken effect.</summary>
    public Task Navigation { get; private set; } = Task.CompletedTask;

    public PageBox BoxOf(int page) => Flow.PageAt(page, Scale, Width);

    /// <summary>The scale at which the widest page is as wide as the screen.</summary>
    public double FitScale => Width / Math.Max(1, Flow.WidestPage);

    public void Show(PageFlow flow)
    {
        Flow = flow;
        _reading = null;
        _atStop = false;
        FitWidth();
    }

    /// <summary>The screen was turned, or the app shares it with another one.</summary>
    public void Resize(double width, double height)
    {
        if (width == Width && height == Height)
            return;
        (double oldFit, double oldScale) = (FitScale, Scale);
        var (page, place) = Flow.Count > 0 ? Corner() : default;
        (Width, Height) = (width, height);
        if (Flow.Count == 0 || width < 1 || height < 1)
            return;
        if (Mode == ReadingMode.Off)
        {
            if (_fitWidth || oldFit <= 0)
                FitWidth();
            else
                Rescale(oldScale / oldFit * FitScale);
            return;
        }
        // Still at the same stop, whatever the new size does to the position.
        _moving = true;
        try { SetView(Scale, OffsetX, OffsetY); }
        finally { _moving = false; }
        Queue(() => KeepPlace(page, place));
    }

    // ---- Moving by hand ---------------------------------------------------

    /// <summary>Moves to a zoom and position, kept inside the document.</summary>
    private void SetView(double scale, double x, double y)
    {
        Scale = Math.Clamp(scale, Math.Min(FitScale / 2, LargestScale), LargestScale);
        OffsetX = Math.Clamp(x, 0, MaxOffsetX);
        OffsetY = Math.Clamp(y, 0, MaxOffsetY);
        if (!_moving)
            _atStop = false;
        Changed?.Invoke();
    }

    public void ScrollTo(double x, double y) => SetView(Scale, x, y);

    /// <summary>Changes the zoom while keeping the point at (x, y) on the screen where it is.</summary>
    public void ZoomTo(double scale, double x, double y)
    {
        if (Flow.Count == 0)
            return;
        _fitWidth = false;
        scale = Math.Clamp(scale, Math.Min(FitScale / 2, LargestScale), LargestScale);
        int page = Flow.IndexAt(OffsetY + y, Scale);
        var before = BoxOf(page);
        double px = (OffsetX + x - before.X) / Scale, py = (OffsetY + y - before.Y) / Scale;
        var after = Flow.PageAt(page, scale, Width);
        SetView(scale, after.X + px * scale - x, after.Y + py * scale - y);
    }

    /// <summary>
    /// The fingers of a pinch were lifted. A column already fills the screen, so another zoom means leaving
    /// the column view. In vertical text it changes how much of each line fits.
    /// </summary>
    /// <param name="before">The scale when the pinch began.</param>
    public void EndZoom(double before)
    {
        if (Flow.Count == 0 || Scale == before)
            return;
        if (Mode == ReadingMode.Vertical)
        {
            _verticalZoom = Math.Clamp(_verticalZoom * Scale / before, 0.5, 8);
            if (Math.Abs(_verticalZoom - 1) < 0.08)
                _verticalZoom = 1;
            Queue(() => RefreshStops(show: true));
            return;
        }
        if (Mode == ReadingMode.Columns)
            Leave();
        // Close to the full width is meant to be the full width.
        if (Math.Abs(Scale / FitScale - 1) < 0.04)
            FitWidth();
        else
            Changed?.Invoke();
    }

    private void Leave()
    {
        (Mode, Columns, _reading, _atStop, _verticalZoom) = (ReadingMode.Off, 0, null, false, 1);
    }

    /// <summary>Leaves the reading modes and shows the page at full width.</summary>
    public void FitWholeWidth()
    {
        Leave();
        FitWidth();
    }

    private void FitWidth()
    {
        _fitWidth = true;
        if (Flow.Count > 0 && Width >= 1)
            Rescale(FitScale);
        else
            Changed?.Invoke();
    }

    /// <summary>Another zoom, with the same part of the page at the top of the screen.</summary>
    private void Rescale(double scale)
    {
        double y = OffsetY;
        int page = Flow.IndexAt(y, Scale);
        double down = (y - BoxOf(page).Y) / Scale;
        SetView(scale, OffsetX * scale / Scale, y <= 0 ? 0 : Flow.PageAt(page, scale, Width).Y + down * scale);
    }

    /// <summary>The page being read: the one at the top of the screen, once a quarter of it has gone past.</summary>
    public int CurrentPage
    {
        get
        {
            if (Mode != ReadingMode.Off && _atStop)
                return _page;
            if (Flow.Count == 0)
                return 0;
            if (MaxOffsetY > 0 && OffsetY >= MaxOffsetY - 1)
                return Flow.Count - 1;
            int top = Flow.IndexAt(OffsetY + PageFlow.Gap + 1, Scale);
            var box = BoxOf(top);
            return OffsetY - box.Y > box.Height * 0.75 && top + 1 < Flow.Count ? top + 1 : top;
        }
    }

    public void GoToPage(int page)
    {
        if (Flow.Count == 0)
            return;
        page = Math.Clamp(page, 0, Flow.Count - 1);
        if (Mode == ReadingMode.Off)
            ScrollTo(OffsetX, BoxOf(page).Y - PageFlow.Gap);
        else
            Queue(() => ShowPage(page, last: false));
    }

    // ---- Moving step by step ----------------------------------------------

    /// <summary>Turns column or vertical reading on, starting near what's on the screen now.</summary>
    public void SetMode(ReadingMode mode, int columns = 0)
    {
        if (mode == ReadingMode.Off)
        {
            FitWholeWidth();
            return;
        }
        (Mode, Columns, _reading, _verticalZoom) = (mode, columns, null, 1);
        Queue(() => RefreshStops(show: true));
        Changed?.Invoke();
    }

    /// <summary>One step on (+1) or back (-1).</summary>
    public void Move(int direction)
    {
        if (Flow.Count == 0)
            return;
        if (Mode != ReadingMode.Off)
        {
            Queue(() => MoveStop(direction));
            return;
        }

        // Nearly a screen, or less if that puts the top of a page at the top of the screen. Nothing is
        // skipped, because everything before that point was on the screen already.
        double from = OffsetY, to = Math.Clamp(from + direction * Height * 0.9, 0, MaxOffsetY);
        var tops = Enumerable.Range(0, Flow.Count).Select(p => BoxOf(p).Y - PageFlow.Gap);
        double[] between = direction > 0
            ? tops.Where(t => t > from + 1 && t <= to).Reverse().Take(1).ToArray()
            : tops.Where(t => t < from - 1 && t >= to).Take(1).ToArray();
        ScrollTo(OffsetX, between.Length > 0 ? between[0] : to);
    }

    /// <summary>Runs one step after another, so that quick taps aren't lost or mixed up.</summary>
    private void Queue(Func<Task> step)
    {
        Navigation = Run(Navigation);

        async Task Run(Task before)
        {
            await before;
            try
            {
                await step();
            }
            catch (ObjectDisposedException)
            {
                // The PDF was closed.
            }
            catch (Exception ex)
            {
                Failed?.Invoke(ex);
            }
        }
    }

    private async Task<PageReading?> Read(int page)
    {
        if (Mode == ReadingMode.Off || Flow.Count == 0 || Width < 1 || Height < 1)
            return null;
        var (mode, columns) = (Mode, Columns);
        var reading = await look(page, mode, columns, Width, Height, _verticalZoom);
        return mode == Mode && columns == Columns ? reading : null; // changed meanwhile
    }

    private async Task MoveStop(int direction)
    {
        if (!_atStop || _reading is null)
            await RefreshStops(show: false);
        if (_reading is null)
            return;

        int stop = _stop + direction;
        if (stop >= 0 && stop < _reading.Stops.Count)
            ShowStop(_page, _reading, stop);
        else if (_page + direction >= 0 && _page + direction < Flow.Count)
            await ShowPage(_page + direction, last: direction < 0);
        else
            ShowStop(_page, _reading, _stop); // the first or last step: back to it if it was scrolled away
    }

    private async Task ShowPage(int page, bool last)
    {
        if (await Read(page) is { } reading)
            ShowStop(page, reading, last ? reading.Stops.Count - 1 : 0);
    }

    /// <summary>
    /// The screen has another shape, so the steps are others too. Picks the last one that starts at or before
    /// the place that was being read, which is then still on the screen. The place itself is remembered, so
    /// turning the phone back without reading on gives the same step as before.
    /// </summary>
    /// <param name="page">With <paramref name="place"/>, the corner of the screen before it changed. Only used after scrolling by hand.</param>
    private async Task KeepPlace(int page, (double X, double Y) place)
    {
        bool byHand = !_atStop || _reading is null;
        if (!byHand)
            (page, place) = (_page, _place);
        if (await Read(page) is not { } reading)
            return;
        double width = Width;
        var starts = reading.Stops.Select(s => StartOf(s, width)).ToList();
        if (byHand)
            place.X = starts[Nearest(starts, place)].X;
        int step = starts.FindLastIndex(s =>
            // Columns: further up in the same one. Upright lines: the same line or one to the right of it.
            s.Y <= place.Y + 0.5 && (Mode == ReadingMode.Vertical ? s.X >= place.X - 0.5 : Math.Abs(s.X - place.X) < 0.5));
        ShowStop(page, reading, step >= 0 ? step : Nearest(starts, place));
        _place = place;
    }

    private static int Nearest(List<(double X, double Y)> starts, (double X, double Y) place) =>
        Enumerable.Range(0, starts.Count).MinBy(i => Math.Abs(starts[i].X - place.X) + Math.Abs(starts[i].Y - place.Y));

    /// <summary>The page at the corner of the screen where reading starts, and the point of that page there.</summary>
    private (int Page, (double X, double Y) Place) Corner()
    {
        int page = CurrentPage;
        var box = BoxOf(page);
        return (page, ((OffsetX + (Mode == ReadingMode.Vertical ? Width : 0) - box.X) / Scale, (OffsetY - box.Y) / Scale));
    }

    /// <summary>The corner of the screen where reading starts: top right for vertical text, otherwise top left.</summary>
    private (double X, double Y) StartOf(ReadingStop stop, double width) =>
        (stop.X + (Mode == ReadingMode.Vertical ? width / stop.Scale : 0), stop.Y);

    /// <summary>Works out the stops again, after a zoom or scrolling by hand, and picks the nearest one.</summary>
    private async Task RefreshStops(bool show)
    {
        var (page, place) = _atStop && _reading is { } old ? (_page, StartOf(old.Stops[_stop], _stopWidth)) : Corner();
        if (await Read(page) is not { } reading)
            return;
        double width = Width;
        int nearest = Nearest(reading.Stops.Select(s => StartOf(s, width)).ToList(), place);
        if (show)
            ShowStop(page, reading, nearest);
        else
            (_page, _reading, _stop) = (page, reading, nearest);
    }

    private void ShowStop(int page, PageReading reading, int index)
    {
        (_page, _reading, _stop, _stopWidth, _atStop) = (page, reading, index, Width, true);
        var stop = reading.Stops[index];
        _place = StartOf(stop, Width);
        double scale = Math.Clamp(stop.Scale, Math.Min(FitScale / 2, LargestScale), LargestScale);
        var box = Flow.PageAt(page, scale, Width);
        _moving = true;
        try { SetView(scale, box.X + stop.X * scale, box.Y + stop.Y * scale); }
        finally { _moving = false; }

        // Have the next page ready, so that the next step doesn't pause at the end of this one.
        if (page + 1 < Flow.Count)
            _ = Prepare(page + 1);
    }

    private async Task Prepare(int page)
    {
        try
        {
            await look(page, Mode, Columns, Width, Height, _verticalZoom);
        }
        catch (Exception)
        {
            // Only a head start: the page is looked at again when it's needed.
        }
    }
}
