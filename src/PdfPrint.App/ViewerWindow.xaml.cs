using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PdfPrint.Core.Logging;
using PdfPrint.Core.Pdf;
using PdfPrint.Core.Reading;

namespace PdfPrint.App;

/// <summary>Shows one PDF. Printing stays in the main window; the Print button only takes you there.</summary>
public partial class ViewerWindow : Window
{
    private const double ZoomStep = 1.2, ScrollStep = 60;

    private readonly string _path;
    private readonly Action<string> _print;
    private PdfDocument? _pdf;
    private PageAnalyser? _analyser;
    private bool _fitWidth = true;
    private bool _closed;

    // Reading with Page Down (columns or vertical text).
    private ReadingMode _mode;
    private int _columns;              // 0 = find them
    private double _verticalZoom = 1;  // 1 = whole lines fit the window
    private int _page, _stop;
    private PageReading? _reading;
    private bool _atStop;              // false after scrolling by hand
    private bool _moving;
    private Task _navigation = Task.CompletedTask;

    /// <param name="print">Called with the path when Print is pressed.</param>
    public ViewerWindow(string path, Action<string> print)
    {
        InitializeComponent();
        _path = path;
        _print = print;
        Title = $"{Path.GetFileName(path)} – {App.AppName}";

        Pages.ViewChanged += (_, _) => OnViewChanged();
        Pages.SizeChanged += (_, _) => OnPagesResized();
        Closed += (_, _) =>
        {
            _closed = true;
            Pages.Clear();
            var pdf = _pdf;
            _pdf = null;
            _analyser = null;
            // A render may still hold PDFium's lock, so don't make the window wait for it.
            if (pdf is not null)
                Task.Run(pdf.Dispose);
        };
    }

    internal PageCanvas Canvas => Pages;
    internal ReadingMode Mode => _mode;
    internal (int Page, int Stop) Position => (_page, _stop);

    /// <summary>Completes when the last key press or click has taken effect.</summary>
    internal Task Navigation => _navigation;

    /// <returns>False if the PDF couldn't be opened; the user has been told and the window should close.</returns>
    public async Task<bool> LoadAsync()
    {
        PdfDocument pdf;
        try
        {
            pdf = await Task.Run(() => PdfDocument.Open(_path));
        }
        catch (PdfLoadException ex)
        {
            if (!_closed)
                MessageBox.Show(this, ex.Message, App.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (_closed || pdf.PageCount == 0)
        {
            if (!_closed)
                MessageBox.Show(this, $"'{Path.GetFileName(_path)}' has no pages.", App.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
            pdf.Dispose();
            return false;
        }

        _pdf = pdf;
        _analyser = new PageAnalyser(pdf);
        PageCountText.Text = $"of {pdf.PageCount}";
        Pages.Show(pdf);
        FitWidth();
        Pages.Focus();
        return true;
    }

    // ---- Position -------------------------------------------------------

    private double FitScale => Pages.ActualWidth / Math.Max(1, Pages.Flow.WidestPage);

    private void FitWidth()
    {
        if (_pdf is null)
            return;
        _fitWidth = true;
        double y = Pages.OffsetY;
        int page = Pages.Flow.IndexAt(y, Pages.Scale);
        double down = (y - Pages.BoxOf(page, Pages.Scale).Y) / Pages.Scale;
        double scale = Math.Clamp(FitScale, PageCanvas.MinScale, PageCanvas.MaxScale);
        Pages.SetView(scale, 0, y <= 0 ? 0 : Pages.BoxOf(page, scale).Y + down * scale);
    }

    /// <summary>The page being read: the one at the top of the window, once a quarter of it has gone past.</summary>
    internal int CurrentPage
    {
        get
        {
            if (_mode != ReadingMode.Off && _atStop)
                return _page;
            if (Pages.Flow.Count == 0)
                return 0;
            if (Pages.MaxOffsetY > 0 && Pages.OffsetY >= Pages.MaxOffsetY - 1)
                return Pages.Flow.Count - 1;
            int top = Pages.Flow.IndexAt(Pages.OffsetY + PageFlow.Gap + 1, Pages.Scale);
            double hidden = Pages.OffsetY - Pages.BoxOf(top, Pages.Scale).Y;
            return hidden > Pages.BoxOf(top, Pages.Scale).Height * 0.75 && top + 1 < Pages.Flow.Count ? top + 1 : top;
        }
    }

    private void OnViewChanged()
    {
        if (!_moving)
            _atStop = false;

        VerticalBar.Maximum = Pages.MaxOffsetY;
        VerticalBar.ViewportSize = Pages.ActualHeight;
        VerticalBar.LargeChange = Math.Max(1, Pages.ActualHeight * 0.9);
        VerticalBar.SmallChange = ScrollStep;
        VerticalBar.Value = Pages.OffsetY;
        HorizontalBar.Maximum = Pages.MaxOffsetX;
        HorizontalBar.ViewportSize = Pages.ActualWidth;
        HorizontalBar.LargeChange = Math.Max(1, Pages.ActualWidth * 0.9);
        HorizontalBar.SmallChange = ScrollStep;
        HorizontalBar.Value = Pages.OffsetX;
        HorizontalBar.Visibility = Pages.MaxOffsetX > 0.5 ? Visibility.Visible : Visibility.Hidden;

        ZoomText.Text = $"{Pages.Scale / PageCanvas.ActualSize:P0}";
        if (!PageBox.IsKeyboardFocused)
            PageBox.Text = (CurrentPage + 1).ToString();
    }

    private void OnPagesResized()
    {
        if (_pdf is null)
            return;
        if (_mode == ReadingMode.Off && _fitWidth)
        {
            FitWidth();
            return;
        }
        // Still at the same stop, whatever the new size does to the position.
        _moving = true;
        try { Pages.SetView(Pages.Scale, Pages.OffsetX, Pages.OffsetY); }
        finally { _moving = false; }
        if (_mode != ReadingMode.Off)
            Queue(RefreshStops);
    }

    private void ScrollTo(double x, double y) => Pages.SetView(Pages.Scale, x, y);

    internal void GoToPage(int page)
    {
        if (_pdf is null)
            return;
        page = Math.Clamp(page, 0, _pdf.PageCount - 1);
        if (_mode == ReadingMode.Off)
            ScrollTo(Pages.OffsetX, Pages.BoxOf(page, Pages.Scale).Y - PageFlow.Gap);
        else
            Queue(() => ShowPage(page, last: false));
    }

    // ---- Zoom -----------------------------------------------------------

    internal void Zoom(double factor, Point? at = null)
    {
        if (_pdf is null)
            return;
        if (_mode == ReadingMode.Vertical)
        {
            _verticalZoom = Math.Clamp(_verticalZoom * factor, 0.5, 8);
            if (Math.Abs(_verticalZoom - 1) < 0.01)
                _verticalZoom = 1;
            Queue(RefreshStops);
            return;
        }
        // A column already fills the window, so another zoom means leaving the column view.
        if (_mode == ReadingMode.Columns)
            SetMode(ReadingMode.Off);
        _fitWidth = false;
        Pages.ZoomTo(Pages.Scale * factor, at ?? new Point(Pages.ActualWidth / 2, Pages.ActualHeight / 2));
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => Zoom(ZoomStep);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => Zoom(1 / ZoomStep);
    private void FitWidth_Click(object sender, RoutedEventArgs e) => FitWholeWidth();

    internal void FitWholeWidth()
    {
        SetMode(ReadingMode.Off);
        FitWidth();
    }

    // ---- Reading with Page Down -----------------------------------------

    /// <summary>Turns column or vertical reading on, starting near what's in the window now, or off.</summary>
    internal void SetMode(ReadingMode mode, int columns = 0)
    {
        _mode = mode;
        _columns = columns;
        _verticalZoom = 1;
        _reading = null;
        ColumnsButton.IsChecked = mode == ReadingMode.Columns;
        VerticalButton.IsChecked = mode == ReadingMode.Vertical;
        ShowNote(null);
        if (mode != ReadingMode.Off && _pdf is not null)
            Queue(RefreshStops);
    }

    private void Columns_Click(object sender, RoutedEventArgs e)
    {
        if (ColumnsButton.IsChecked == true)
            SetMode(ReadingMode.Columns, ColumnCountBox.SelectedIndex);
        else
            FitWholeWidth();
        Pages.Focus();
    }

    private void Vertical_Click(object sender, RoutedEventArgs e)
    {
        if (VerticalButton.IsChecked == true)
            SetMode(ReadingMode.Vertical);
        else
            FitWholeWidth();
        Pages.Focus();
    }

    private void ColumnCountBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _pdf is null)
            return;
        // Choosing a number of columns asks for the column view; going back to Automatic only updates it.
        if (_mode == ReadingMode.Columns || ColumnCountBox.SelectedIndex > 0)
            SetMode(ReadingMode.Columns, ColumnCountBox.SelectedIndex);
        Pages.Focus();
    }

    /// <summary>Page Down (+1) or Page Up (-1).</summary>
    internal void Move(int direction)
    {
        if (_mode == ReadingMode.Off)
            ScrollTo(Pages.OffsetX, Pages.OffsetY + direction * Pages.ActualHeight * 0.9);
        else
            Queue(() => MoveStop(direction));
    }

    /// <summary>Runs one step after another, so that quick key presses aren't lost or mixed up.</summary>
    private void Queue(Func<Task> step)
    {
        _navigation = Run(_navigation);

        async Task Run(Task before)
        {
            await before;
            try
            {
                await step();
            }
            catch (ObjectDisposedException)
            {
                // The window was closed.
            }
            catch (PdfLoadException ex)
            {
                Log.Error("Couldn't read a page", ex);
                ShowNote(ex.Message);
            }
        }
    }

    private async Task<PageReading?> Read(int page)
    {
        if (_analyser is not { } analyser || _mode == ReadingMode.Off || Pages.ActualWidth < 1 || Pages.ActualHeight < 1)
            return null;
        var (mode, columns, width, height, zoom) = (_mode, _columns, Pages.ActualWidth, Pages.ActualHeight, _verticalZoom);
        var reading = await Task.Run(() => analyser.Read(page, mode, columns, width, height, zoom));
        return mode == _mode ? reading : null; // switched off meanwhile
    }

    private async Task MoveStop(int direction)
    {
        if (!_atStop || _reading is null)
            await RefreshStops(show: false);
        if (_reading is null || _pdf is null)
            return;

        int stop = _stop + direction;
        if (stop >= 0 && stop < _reading.Stops.Count)
            ShowStop(_page, _reading, stop);
        else if (_page + direction >= 0 && _page + direction < _pdf.PageCount)
            await ShowPage(_page + direction, last: direction < 0);
    }

    private async Task ShowPage(int page, bool last)
    {
        if (await Read(page) is { } reading)
            ShowStop(page, reading, last ? reading.Stops.Count - 1 : 0);
    }

    private Task RefreshStops() => RefreshStops(show: true);

    /// <summary>Works out the stops again, after a zoom, a resize or scrolling by hand, and picks the nearest one.</summary>
    private async Task RefreshStops(bool show)
    {
        // Compare the corner where reading starts: top right for vertical text, otherwise top left.
        bool fromRight = _mode == ReadingMode.Vertical;
        double x, y;
        int page;
        if (_atStop && _reading is { } old)
        {
            page = _page;
            x = old.Stops[_stop].X + (fromRight ? _stopWidth / old.Stops[_stop].Scale : 0);
            y = old.Stops[_stop].Y;
        }
        else
        {
            page = CurrentPage;
            var box = Pages.BoxOf(page, Pages.Scale);
            x = (Pages.OffsetX + (fromRight ? Pages.ActualWidth : 0) - box.X) / Pages.Scale;
            y = (Pages.OffsetY - box.Y) / Pages.Scale;
        }

        if (await Read(page) is not { } reading)
            return;
        double width = Pages.ActualWidth;
        int nearest = Enumerable.Range(0, reading.Stops.Count).MinBy(i =>
        {
            var s = reading.Stops[i];
            return Math.Abs(s.X + (fromRight ? width / s.Scale : 0) - x) + Math.Abs(s.Y - y);
        });
        if (show)
            ShowStop(page, reading, nearest);
        else
            (_page, _reading, _stop) = (page, reading, nearest);
    }

    private double _stopWidth; // the window's width when the stop was shown

    private void ShowStop(int page, PageReading reading, int index)
    {
        (_page, _reading, _stop, _stopWidth, _atStop) = (page, reading, index, Pages.ActualWidth, true);
        var stop = reading.Stops[index];
        double scale = Math.Clamp(stop.Scale, PageCanvas.MinScale, PageCanvas.MaxScale);
        var box = Pages.BoxOf(page, scale);
        _moving = true;
        try { Pages.SetView(scale, box.X + stop.X * scale, box.Y + stop.Y * scale); }
        finally { _moving = false; }

        ShowNote(reading.Found ? null
            : _mode == ReadingMode.Vertical ? "This page doesn't look like vertical text, so it's shown at full width."
            : "No columns found on this page, so it's shown at full width. You can choose the number of columns above.");

        // Have the next page ready, so that Page Down doesn't pause at the end of this one.
        if (_analyser is { } analyser && _pdf is { } pdf && page + 1 < pdf.PageCount)
        {
            var (mode, columns) = (_mode, _columns);
            _ = Task.Run(() =>
            {
                try
                {
                    if (mode == ReadingMode.Vertical)
                        analyser.Vertical(page + 1);
                    else
                        analyser.Blocks(page + 1, columns);
                }
                catch (Exception ex) when (ex is ObjectDisposedException or PdfLoadException)
                {
                    // Only a head start: the page is looked at again when it's needed.
                }
            });
        }
    }

    private void ShowNote(string? text)
    {
        NoteText.Text = text ?? "";
        // Hidden keeps the height, so the note coming and going doesn't resize the page.
        NoteBar.Visibility = text is not null ? Visibility.Visible : _mode == ReadingMode.Off ? Visibility.Collapsed : Visibility.Hidden;
    }

    // ---- Input ----------------------------------------------------------

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (_pdf is null)
            return;
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool typing = PageBox.IsKeyboardFocused || ColumnCountBox.IsKeyboardFocusWithin || ColumnCountBox.IsDropDownOpen;
        if (!HandleKey(e.Key, ctrl, typing))
            return;
        e.Handled = true;
    }

    /// <returns>True if the key did something.</returns>
    internal bool HandleKey(Key key, bool ctrl, bool typing)
    {
        switch (key)
        {
            case Key.PageDown: Move(+1); return true;
            case Key.PageUp: Move(-1); return true;
            case Key.OemPlus or Key.Add when ctrl: Zoom(ZoomStep); return true;
            case Key.OemMinus or Key.Subtract when ctrl: Zoom(1 / ZoomStep); return true;
            case Key.D0 or Key.NumPad0 when ctrl: FitWholeWidth(); return true;
        }
        if (typing || ctrl || _pdf is null)
            return false;
        switch (key)
        {
            case Key.Home: GoToPage(0); return true;
            case Key.End when _mode == ReadingMode.Off: ScrollTo(Pages.OffsetX, Pages.MaxOffsetY); return true;
            case Key.End:
                int last = _pdf.PageCount - 1;
                Queue(() => ShowPage(last, last: true));
                return true;
            case Key.Up: ScrollTo(Pages.OffsetX, Pages.OffsetY - ScrollStep); return true;
            case Key.Down: ScrollTo(Pages.OffsetX, Pages.OffsetY + ScrollStep); return true;
            case Key.Left: ScrollTo(Pages.OffsetX - ScrollStep, Pages.OffsetY); return true;
            case Key.Right: ScrollTo(Pages.OffsetX + ScrollStep, Pages.OffsetY); return true;
            default: return false;
        }
    }

    private void Pages_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        double turns = e.Delta / 120.0;
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            Zoom(Math.Pow(ZoomStep, turns), e.GetPosition(Pages));
        else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            ScrollTo(Pages.OffsetX - turns * 2 * ScrollStep, Pages.OffsetY);
        else
            ScrollTo(Pages.OffsetX, Pages.OffsetY - turns * 2 * ScrollStep);
        e.Handled = true;
    }

    private void Pages_MouseDown(object sender, MouseButtonEventArgs e) => Pages.Focus();

    private void ScrollBar_Scroll(object sender, ScrollEventArgs e) => ScrollTo(HorizontalBar.Value, VerticalBar.Value);

    private void PageBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;
        if (int.TryParse(PageBox.Text.Trim(), out int page))
            GoToPage(page - 1);
        Pages.Focus();
        e.Handled = true;
    }

    private void PageBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => PageBox.SelectAll();

    private void PageBox_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e) => PageBox.Text = (CurrentPage + 1).ToString();

    private void Print_Click(object sender, RoutedEventArgs e) => _print(_path);
}
