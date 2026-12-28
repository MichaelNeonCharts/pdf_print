using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using Android.Text;
using Android.Util;
using Android.Views;
using Android.Views.InputMethods;
using Android.Widget;
using PdfPrint.Core.Pdf;
using PdfPrint.Core.Reading;
using Uri = Android.Net.Uri;

namespace PdfPrint.Droid;

/// <summary>Shows one PDF: the one that the user picked, or tapped in another app.</summary>
[Activity(Name = "pdfprint.viewer.ViewerActivity", Exported = true, ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize |
    ConfigChanges.SmallestScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden | ConfigChanges.UiMode)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault], DataScheme = "content", DataMimeType = "application/pdf")]
public sealed class ViewerActivity : Activity
{
    private const string Tag = "PdfView", PageKey = "page", ModeKey = "mode", ColumnsKey = "columns", TurnKey = "turn";
    private const string VolumeKey = "volumeButtons";

    private Reader _reader = null!;
    private PageView _view = null!;
    private ToggleButton _columns = null!, _vertical = null!;
    private Button _page = null!;
    private ImageButton _turn = null!, _more = null!;
    private TextView _note = null!;
    private PdfDocument? _pdf;
    private PageAnalyser? _analyser;
    private bool _volumeButtons;
    private string _described = "";

    private ISharedPreferences Settings => GetSharedPreferences("settings", FileCreationMode.Private)!;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.viewer);
        _columns = FindViewById<ToggleButton>(Resource.Id.columns)!;
        _vertical = FindViewById<ToggleButton>(Resource.Id.vertical)!;
        _page = FindViewById<Button>(Resource.Id.page)!;
        _turn = FindViewById<ImageButton>(Resource.Id.turn)!;
        _more = FindViewById<ImageButton>(Resource.Id.more)!;
        _note = FindViewById<TextView>(Resource.Id.note)!;
        _volumeButtons = Settings.GetBoolean(VolumeKey, true);

        _reader = new Reader(LookAt);
        _reader.Changed += ShowState;
        _reader.Failed += ex =>
        {
            Log.Error(Tag, $"Couldn't turn the page: {ex}");
            Toast.MakeText(this, Resource.String.page_failed, ToastLength.Short)!.Show();
        };
        _view = new PageView(this, _reader);
        _view.Tapped += _reader.Move;
        FindViewById<FrameLayout>(Resource.Id.pages)!.AddView(_view, 0);

        _columns.Click += (_, _) => _reader.SetMode(_columns.Checked ? ReadingMode.Columns : ReadingMode.Off);
        _vertical.Click += (_, _) => _reader.SetMode(_vertical.Checked ? ReadingMode.Vertical : ReadingMode.Off);
        _page.Click += (_, _) => AskForPage();
        _turn.Click += (_, _) => RequestedOrientation = IsSideways(Resources!.Configuration!) ? ScreenOrientation.Portrait : ScreenOrientation.SensorLandscape;
        _more.Click += (_, _) => ShowMenu();
        if (savedInstanceState?.ContainsKey(TurnKey) == true)
            RequestedOrientation = (ScreenOrientation)savedInstanceState.GetInt(TurnKey);
        FitBar(Resources!.Configuration!);

        Load(Intent?.Data, savedInstanceState);
    }

    // ---- Opening ----------------------------------------------------------

    private async void Load(Uri? uri, Bundle? saved)
    {
        PdfDocument pdf;
        try
        {
            // Other apps can start this screen too, so it only takes what Android lets this app read.
            if (uri?.Scheme != ContentResolver.SchemeContent)
                throw new Java.IO.IOException("Not a content address.");
            pdf = await Task.Run(() => Open(uri));
        }
        catch (Exception ex)
        {
            Log.Error(Tag, $"Couldn't open the PDF: {ex}");
            ShowProblem(ex switch
            {
                PdfLoadException { WrongPassword: true } => Resource.String.needs_password,
                PdfLoadException => Resource.String.not_a_pdf,
                System.OutOfMemoryException or Java.Lang.OutOfMemoryError => Resource.String.too_big,
                _ => Resource.String.cant_read,
            });
            return;
        }

        if (IsDestroyed || IsFinishing || pdf.PageCount == 0)
        {
            bool empty = pdf.PageCount == 0;
            _ = Task.Run(pdf.Dispose);
            if (empty)
                ShowProblem(Resource.String.not_a_pdf);
            return;
        }

        _pdf = pdf;
        _analyser = new PageAnalyser(pdf);
        FindViewById(Resource.Id.opening)!.Visibility = ViewStates.Gone;
        _columns.Enabled = _vertical.Enabled = _page.Enabled = _more.Enabled = true;
        _view.Show(pdf);
        if (saved is not null)
        {
            _reader.GoToPage(saved.GetInt(PageKey));
            if ((ReadingMode)saved.GetInt(ModeKey) is var mode and not ReadingMode.Off)
                _reader.SetMode(mode, saved.GetInt(ColumnsKey));
        }
        ShowState();
    }

    /// <summary>
    /// Copies the PDF first, because it may come from an online drive and PDFium needs all of it. The copy
    /// is deleted as soon as it's in memory.
    /// </summary>
    private PdfDocument Open(Uri uri)
    {
        string copy = System.IO.Path.Combine(CacheDir!.AbsolutePath, $"{Guid.NewGuid():N}.pdf");
        try
        {
            using (var from = ContentResolver!.OpenInputStream(uri) ?? throw new Java.IO.IOException("No data."))
            using (var to = File.Create(copy))
                from.CopyTo(to);
            return PdfDocument.Open(copy);
        }
        finally
        {
            File.Delete(copy);
        }
    }

    private void ShowProblem(int message)
    {
        if (IsDestroyed || IsFinishing)
            return;
        var dialog = new AlertDialog.Builder(this)
            .SetTitle(Resource.String.cant_open)!
            .SetMessage(message)!
            .SetPositiveButton(Resource.String.ok, (_, _) => { })!
            .Create()!;
        dialog.DismissEvent += (_, _) => Finish();
        dialog.Show();
    }

    protected override void OnSaveInstanceState(Bundle outState)
    {
        base.OnSaveInstanceState(outState);
        outState.PutInt(TurnKey, (int)RequestedOrientation);
        if (_pdf is null)
            return;
        outState.PutInt(PageKey, _reader.CurrentPage);
        outState.PutInt(ModeKey, (int)_reader.Mode);
        outState.PutInt(ColumnsKey, _reader.Columns);
    }

    protected override void OnDestroy()
    {
        _reader.Changed -= ShowState;
        _view.Clear();
        var pdf = _pdf;
        _pdf = null;
        _analyser = null;
        // A render may still hold PDFium's lock, so don't make the screen wait for it.
        if (pdf is not null)
            Task.Run(pdf.Dispose);
        base.OnDestroy();
    }

    // ---- State ------------------------------------------------------------

    private Task<PageReading> LookAt(int page, ReadingMode mode, int columns, double width, double height, double zoom)
    {
        var analyser = _analyser ?? throw new ObjectDisposedException(nameof(PageAnalyser));
        return Task.Run(() => analyser.Read(page, mode, columns, width, height, zoom));
    }

    private void ShowState()
    {
        if (_pdf is null)
            return;
        // Runs for every movement of a swipe, so it only touches what's different.
        string page = $"{_reader.CurrentPage + 1} / {_pdf.PageCount}";
        string described = $"Page {_reader.CurrentPage + 1} of {_pdf.PageCount}"
            + (_reader.Step is { } step ? $", step {step.Index + 1} of {step.Count}" : "");
        if (described != _described)
        {
            _described = described;
            _page.Text = page;
            _view.ContentDescription = described;
        }
        if (_columns.Checked != (_reader.Mode == ReadingMode.Columns))
            _columns.Checked = !_columns.Checked;
        if (_vertical.Checked != (_reader.Mode == ReadingMode.Vertical))
            _vertical.Checked = !_vertical.Checked;

        var note = _reader.Found ? ViewStates.Gone : ViewStates.Visible;
        if (note != _note.Visibility)
        {
            _note.SetText(_reader.Mode == ReadingMode.Vertical ? Resource.String.no_vertical : Resource.String.no_columns);
            _note.Visibility = note;
        }
    }

    // ---- Turning ----------------------------------------------------------

    // Until the button is used, the app turns with the phone if Android's auto-rotate is on. From then on
    // the button decides, for as long as this PDF is open, so that auto-rotate can stay off.

    private static bool IsSideways(Configuration screen) => screen.Orientation == Android.Content.Res.Orientation.Landscape;

    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        FitBar(newConfig);
    }

    /// <summary>A slimmer bar sideways, where there's little height to spare.</summary>
    private void FitBar(Configuration screen)
    {
        var bar = FindViewById(Resource.Id.bar)!;
        var size = bar.LayoutParameters!;
        size.Height = Resources!.GetDimensionPixelSize(IsSideways(screen) ? Resource.Dimension.bar_sideways : Resource.Dimension.bar_upright);
        bar.LayoutParameters = size;
        _turn.ContentDescription = GetString(IsSideways(screen) ? Resource.String.turn_upright : Resource.String.turn_sideways);
        // Beside another app, Android decides the shape.
        _turn.Visibility = IsInMultiWindowMode ? ViewStates.Gone : ViewStates.Visible;
    }

    // ---- Buttons ----------------------------------------------------------

    /// <summary>Volume down moves on and volume up goes back, unless the user has switched that off.</summary>
    public override bool DispatchKeyEvent(KeyEvent? e)
    {
        if (e is null || !_volumeButtons || _pdf is null || e.KeyCode is not (Keycode.VolumeDown or Keycode.VolumeUp))
            return base.DispatchKeyEvent(e);
        // One step for each press: holding the button down would race through the pages.
        if (e.Action == KeyEventActions.Down && e.RepeatCount == 0)
            _reader.Move(e.KeyCode == Keycode.VolumeDown ? +1 : -1);
        return true;
    }

    private void ShowMenu()
    {
        var popup = new PopupMenu(this, _more);
        popup.Inflate(Resource.Menu.viewer_menu);
        var menu = popup.Menu!;
        menu.FindItem(Resource.Id.menu_volume)!.SetChecked(_volumeButtons);
        menu.FindItem(_reader.Columns switch
        {
            1 => Resource.Id.menu_columns_1,
            2 => Resource.Id.menu_columns_2,
            3 => Resource.Id.menu_columns_3,
            _ => Resource.Id.menu_columns_auto,
        })!.SetChecked(true);

        popup.MenuItemClick += (_, e) =>
        {
            int id = e.Item!.ItemId;
            if (id == Resource.Id.menu_fit_width)
                _reader.FitWholeWidth();
            else if (id == Resource.Id.menu_columns_auto)
                _reader.SetMode(ReadingMode.Columns);
            else if (id == Resource.Id.menu_columns_1)
                _reader.SetMode(ReadingMode.Columns, 1);
            else if (id == Resource.Id.menu_columns_2)
                _reader.SetMode(ReadingMode.Columns, 2);
            else if (id == Resource.Id.menu_columns_3)
                _reader.SetMode(ReadingMode.Columns, 3);
            else if (id == Resource.Id.menu_volume)
                SetVolumeButtons(!_volumeButtons);
            else if (id == Resource.Id.menu_about)
                StartActivity(new Intent(this, typeof(AboutActivity)));
        };
        popup.Show();
    }

    private void SetVolumeButtons(bool on)
    {
        _volumeButtons = on;
        Settings.Edit()!.PutBoolean(VolumeKey, on)!.Apply();
    }

    private void AskForPage()
    {
        if (_pdf is null)
            return;
        var box = new EditText(this)
        {
            InputType = InputTypes.ClassNumber,
            ImeOptions = ImeAction.Go,
            Hint = $"1 – {_pdf.PageCount}",
        };
        box.SetSingleLine();
        int side = (int)(24 * Resources!.DisplayMetrics!.Density);
        var frame = new FrameLayout(this);
        frame.SetPadding(side, side / 3, side, 0);
        frame.AddView(box);

        var dialog = new AlertDialog.Builder(this)
            .SetTitle(Resource.String.go_to_page)!
            .SetView(frame)!
            .SetPositiveButton(Resource.String.go, (_, _) => Go())!
            .SetNegativeButton(Resource.String.cancel, (_, _) => { })!
            .Create()!;
        box.EditorAction += (_, e) =>
        {
            e.Handled = true;
            Go();
            dialog.Dismiss();
        };
        dialog.Window?.SetSoftInputMode(SoftInput.StateAlwaysVisible);
        dialog.Show();
        box.RequestFocus();

        void Go()
        {
            if (int.TryParse(box.Text, out int page))
                _reader.GoToPage(page - 1);
        }
    }
}
