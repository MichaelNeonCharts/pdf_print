using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using PdfPrint.Core;
using PdfPrint.Core.Imposition;
using PageRange = PdfPrint.Core.PageRanges.PageRange;
using PdfPrint.Core.Printers;
using PdfPrint.Core.Printing;

namespace PdfPrint.App;

public partial class MainWindow : Window
{
    private readonly ObservableCollection<FileEntry> _files = [];

    public MainWindow()
    {
        InitializeComponent();

        FileList.ItemsSource = _files;
        _files.CollectionChanged += (_, _) => Refresh();
        JobList.ItemsSource = App.Queue.Jobs;
        ((INotifyCollectionChanged)App.Queue.Jobs).CollectionChanged += (_, _) => UpdateJobsVisibility();
        UpdateJobsVisibility();

        _wanted = App.Settings.LastMode;
        string? windowsDefault = App.DefaultPrinter();
        var printers = App.ListPrinters()
            .Select(name => new PrinterChoice(name, name.Equals(windowsDefault, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        PrinterBox.ItemsSource = printers;
        string? first = PrinterDiscovery.ChoosePrinter(App.Settings.LastPrinter, printers.Select(p => p.Name).ToList(), windowsDefault);
        PrinterBox.SelectedItem = printers.FirstOrDefault(p => p.Name.Equals(first, StringComparison.OrdinalIgnoreCase));

        Closed += (_, _) =>
        {
            foreach (var f in _files)
                f.Forget();
        };

        _ = CheckPrinterAsync();
    }

    /// <summary>What the printer list shows.</summary>
    internal sealed record PrinterChoice(string Name, bool IsDefault)
    {
        public override string ToString() => IsDefault ? $"{Name}  (Windows default)" : Name;
    }

    /// <summary>
    /// The layout that will print. Buttons only select; nothing prints until the Print button is pressed.
    /// Null while the printer is being checked, or if it can't do anything suitable.
    /// </summary>
    private PrintMode? _selected;

    /// <summary>The layout the user last chose. It comes back when a printer that can do it is selected.</summary>
    private PrintMode _wanted;

    /// <summary>What the selected printer can do; null while it's being checked.</summary>
    private PrinterCapabilities? _printer;

    private string? PrinterName => (PrinterBox.SelectedItem as PrinterChoice)?.Name;

    private static readonly TimeSpan PrinterPatience = TimeSpan.FromSeconds(10);

    public void AddFiles(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            if (!path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
                continue;
            if (_files.Any(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
                continue;

            var entry = new FileEntry(path);
            entry.PropertyChanged += (_, _) => Refresh();
            _files.Add(entry);
            _ = entry.LoadAsync();
        }

        if (FileList.SelectedItem is null && _files.Count > 0)
            FileList.SelectedIndex = 0;
    }

    /// <summary>Adds a file if it isn't in the list yet, and selects it.</summary>
    public void SelectFile(string path)
    {
        AddFiles([path]);
        FileList.SelectedItem = _files.FirstOrDefault(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
    }

    private void Refresh()
    {
        DropHint.Visibility = _files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        var selected = FileList.SelectedItem as FileEntry;
        RemoveButton.IsEnabled = selected is not null;
        ViewButton.IsEnabled = selected?.CanView == true;
        PasswordButton.Visibility = selected?.PrintBlocked == true ? Visibility.Visible : Visibility.Collapsed;
        Preview.Source = selected?.Thumbnail;

        var ready = _files.Where(f => f.IsOk).ToList();
        bool any = ready.Count > 0;

        int SheetsFor(PrintMode mode) => ready.Sum(f => SheetCounter.Sheets(mode, PagesToPrint(f)));

        foreach (var (button, info, mode, idle) in Layouts())
        {
            var check = _printer?.Check(mode);
            button.IsEnabled = check?.Support != LayoutSupport.No;
            button.ToolTip = check?.Detail;
            string normal = any ? SheetCounter.Count(SheetsFor(mode), mode == PrintMode.BookletA3 ? "A3 sheet" : "sheet") : idle;
            info.Text = check switch
            {
                { Support: LayoutSupport.No } => check.Short,
                _ when any && mode.IsBooklet() => $"{normal}, {(mode == PrintMode.BookletA3 ? "folds to A4" : "folds to A5")}",
                _ => normal,
            };
        }

        PrintButton.IsEnabled = any && _selected is not null && !_printCooldown;
        if (!any)
        {
            Summary.Text = _files.Count == 0 ? "Add a PDF to print." : "None of the files can be printed.";
        }
        else if (PrinterName is not { } printer)
        {
            Summary.Text = "Choose a printer.";
        }
        else if (_printer is null)
        {
            Summary.Text = $"Checking what {printer} can do…";
        }
        else if (_selected is not { } mode)
        {
            Summary.Text = _printer.IsValid ? "Choose a layout." : $"{printer} can't be found. Choose another printer.";
        }
        else
        {
            string what = ready.Count == 1 ? ready[0].Name : $"{ready.Count} PDFs";
            string unit = $"{mode.Paper()} sheet";
            int each = SheetsFor(mode);
            string amount = int.TryParse(CopiesBox.Text.Trim(), out int c) && c > 1
                ? $"{SheetCounter.Count(each * c, unit)} ({c} copies of {each})"
                : $"{SheetCounter.Count(each, unit)} · 1 copy";
            string extras = (string.IsNullOrWhiteSpace(PagesBox.Text) ? "" : $" · pages {PagesBox.Text.Trim()}")
                          + (GreyBox.IsChecked == true ? " · greyscale" : "")
                          + (ActualSizeBox.IsChecked == true ? " · actual size" : "");
            Summary.Text = $"{what}  →  {mode.DisplayName()} on {printer}\n{amount}{extras}";
        }

        string? note = NoteAboutPrinter();
        PrinterNote.Text = note;
        PrinterNote.Visibility = note is null ? Visibility.Collapsed : Visibility.Visible;

        Title = _files.Count == 1 ? $"{App.AppName} – {_files[0].Name}" : App.AppName;
    }

    private (Button Button, TextBlock Info, PrintMode Mode, string Idle)[] Layouts() =>
    [
        (SingleButton, SingleInfo, PrintMode.SingleA4, "One page per sheet"),
        (DuplexButton, DuplexInfo, PrintMode.DuplexA4, "Flip on long edge"),
        (BookletButton, BookletInfo, PrintMode.BookletA3, "Folds to A4"),
        (BookletA4Button, BookletA4Info, PrintMode.BookletA4, "Folds to A5"),
    ];

    /// <summary>Says when the usual layout had to give way, or when the printer didn't confirm the chosen one.</summary>
    private string? NoteAboutPrinter()
    {
        if (_printer is not { IsValid: true } printer)
            return null;
        if (_selected != _wanted)
        {
            string instead = _selected is { } mode ? $"{mode.DisplayName()} is selected instead." : "Choose another layout.";
            return $"{_wanted.DisplayName()} isn't available on this printer. {instead}";
        }
        return printer.Check(_wanted).Detail;
    }

    /// <summary>Asks the selected printer what it can do and picks the layout to match.</summary>
    private async Task CheckPrinterAsync()
    {
        _printer = null;
        _selected = null;
        ShowSelection();
        if (PrinterName is not { } name)
            return;

        // A network printer that's switched off can keep its driver waiting for a long time.
        var query = App.QueryPrinter(name);
        var caps = await Task.WhenAny(query, Task.Delay(PrinterPatience)) == query ? await query : PrinterCapabilities.Unknown(name);
        if (PrinterName != name)
            return; // another printer was chosen meanwhile

        _printer = caps;
        _selected = caps.Nearest(_wanted);
        ShowSelection();
    }

    private void ShowSelection()
    {
        HighlightSelected();
        Refresh();
    }

    /// <summary>Pages that will print for a file, honouring a valid page range.</summary>
    private int PagesToPrint(FileEntry f)
    {
        if (string.IsNullOrWhiteSpace(PagesBox.Text))
            return f.PageCount;
        try { return PageRange.Parse(PagesBox.Text, f.PageCount).Count; }
        catch (FormatException) { return f.PageCount; }
    }

    private void HighlightSelected()
    {
        foreach (var (button, _, mode, _) in Layouts())
        {
            bool on = mode == _selected;
            button.BorderBrush = on ? (System.Windows.Media.Brush)FindResource("Accent") : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xBB, 0xBB, 0xBB));
            button.BorderThickness = new Thickness(on ? 2 : 1);
            button.Background = on ? (System.Windows.Media.Brush)FindResource("AccentLight") : System.Windows.Media.Brushes.White;
        }
    }

    private void Select(PrintMode mode)
    {
        _wanted = mode;
        if (_printer is not null)
            _selected = mode;
        ShowSelection();
    }

    private void Options_Changed(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) Refresh();
    }

    private void UpdateJobsVisibility() =>
        JobsPanel.Visibility = App.Queue.Jobs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    // ---- Printing -------------------------------------------------------

    private void Single_Click(object sender, RoutedEventArgs e) => Select(PrintMode.SingleA4);
    private void Duplex_Click(object sender, RoutedEventArgs e) => Select(PrintMode.DuplexA4);
    private void Booklet_Click(object sender, RoutedEventArgs e) => Select(PrintMode.BookletA3);
    private void BookletA4_Click(object sender, RoutedEventArgs e) => Select(PrintMode.BookletA4);

    private bool _printCooldown;

    private async void Print_Click(object sender, RoutedEventArgs e)
    {
        if (_selected is not { } mode || !StartPrint(mode))
            return;

        // Guard against an accidental double click sending the job twice.
        _printCooldown = true;
        Refresh();
        await Task.Delay(TimeSpan.FromSeconds(2.5));
        _printCooldown = false;
        Refresh();
    }

    /// <returns>True if jobs were queued.</returns>
    private bool StartPrint(PrintMode mode)
    {
        if (PrinterName is not { } printer)
        {
            Warn("Choose a printer first.");
            return false;
        }

        if (!int.TryParse(CopiesBox.Text.Trim(), out int copies) || copies < 1 || copies > 999)
        {
            Warn("Copies must be a number from 1 to 999.");
            OptionsExpander.IsExpanded = true;
            CopiesBox.Focus();
            return false;
        }

        var files = _files.Where(f => f.IsOk).ToList();
        string? pages = string.IsNullOrWhiteSpace(PagesBox.Text) ? null : PagesBox.Text.Trim();
        if (pages is not null)
        {
            foreach (var f in files)
            {
                try { PageRange.Parse(pages, f.PageCount); }
                catch (FormatException ex)
                {
                    Warn($"Page range for {f.Name}: {ex.Message}");
                    OptionsExpander.IsExpanded = true;
                    PagesBox.Focus();
                    return false;
                }
            }
        }

        int sheets = files.Sum(f => SheetCounter.Sheets(mode, PagesToPrint(f))) * copies;
        if (SheetCounter.NeedsConfirmation(sheets) &&
            !App.Confirm(this, SheetCounter.Question(mode, printer, sheets, files.Count, copies)))
            return false;

        foreach (var f in files)
        {
            App.Enqueue(new PrintRequest
            {
                FilePath = f.Path,
                Mode = mode,
                PrinterName = printer,
                Copies = copies,
                PageRange = pages,
                Greyscale = GreyBox.IsChecked == true,
                ActualSize = ActualSizeBox.IsChecked == true,
                OwnerPassword = f.PasswordForJob(),
            });
        }

        App.Settings.LastMode = _wanted;
        App.Settings.LastPrinter = printer;
        App.SaveSettings();
        return true;
    }

    private void Warn(string message) =>
        MessageBox.Show(this, message, App.AppName, MessageBoxButton.OK, MessageBoxImage.Warning);

    // ---- Help -----------------------------------------------------------

    /// <summary>One page that ships next to the program, so it opens without internet.</summary>
    internal static string InstructionsPath => Path.Combine(AppContext.BaseDirectory, "Instructions.html");

    private void Help_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            App.OpenDocument(InstructionsPath);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException)
        {
            Warn($"Couldn't open the instructions ({InstructionsPath}): {ex.Message}");
        }
    }

    // ---- File list ------------------------------------------------------

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Filter = "PDF files (*.pdf)|*.pdf",
            Multiselect = true,
            Title = "Choose PDF files to print",
        };
        if (dialog.ShowDialog(this) == true)
            AddFiles(dialog.FileNames);
    }

    private void Remove_Click(object sender, RoutedEventArgs e) => RemoveSelected();

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        foreach (var f in _files)
            f.Forget();
        _files.Clear();
    }

    private void View_Click(object sender, RoutedEventArgs e) => ViewSelected();

    private void FileList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Only on a file, not on the empty part of the list or its scroll bar.
        if (e.ChangedButton == MouseButton.Left && e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(FileList, source) is ListBoxItem)
            ViewSelected();
    }

    private void ViewSelected()
    {
        if (FileList.SelectedItem is FileEntry { CanView: true } f)
            App.Current.ShowViewer(f.Path);
    }

    private void Password_Click(object sender, RoutedEventArgs e)
    {
        if (FileList.SelectedItem is FileEntry { PrintBlocked: true } f)
            new PasswordWindow(f) { Owner = this }.ShowDialog();
    }

    private void RemoveSelected()
    {
        if (FileList.SelectedItem is FileEntry f)
        {
            int index = FileList.SelectedIndex;
            f.Forget();
            _files.Remove(f);
            if (_files.Count > 0)
                FileList.SelectedIndex = Math.Min(index, _files.Count - 1);
        }
    }

    private void FileList_SelectionChanged(object sender, SelectionChangedEventArgs e) => Refresh();

    private void FileList_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Delete)
            RemoveSelected();
    }

    private void ClearJobs_Click(object sender, RoutedEventArgs e) => App.Queue.ClearFinished();

    private void PrinterBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PrinterName is { } name && IsLoaded)
        {
            App.Settings.LastPrinter = name;
            App.SaveSettings();
            _ = CheckPrinterAsync();
        }
    }

    // ---- Drag and drop --------------------------------------------------

    private static string[] DroppedPdfs(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] paths
            ? paths.Where(p => p.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) && File.Exists(p)).ToArray()
            : [];

    private void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = DroppedPdfs(e).Length > 0 ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Window_Drop(object sender, DragEventArgs e)
    {
        var pdfs = DroppedPdfs(e);
        if (pdfs.Length == 0)
        {
            Warn("Only PDF files can be printed.");
            return;
        }
        AddFiles(pdfs);
        Activate();
    }
}
