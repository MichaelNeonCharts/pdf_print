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

        var printers = PrinterDiscovery.InstalledPrinters();
        PrinterBox.ItemsSource = printers;
        PrinterBox.SelectedItem = PrinterDiscovery.ChoosePrinter(App.Settings.LastPrinter);

        Closed += (_, _) =>
        {
            foreach (var f in _files)
                f.Forget();
        };

        _selected = App.Settings.LastMode;
        HighlightSelected();
        Refresh();
    }

    /// <summary>Mode buttons only select; nothing prints until the Print button is pressed.</summary>
    private PrintMode _selected;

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

        string single = Sheets(ready.Sum(f => PagesToPrint(f)));
        string duplex = Sheets(ready.Sum(f => (PagesToPrint(f) + 1) / 2));
        string booklet = Sheets(ready.Sum(f => BookletImposer.SheetCount(Math.Max(1, PagesToPrint(f)))), "A3 sheet");
        SingleInfo.Text = any ? single : "One page per sheet";
        DuplexInfo.Text = any ? duplex : "Flip on long edge";
        BookletInfo.Text = any ? booklet : "Fold to an A4 booklet";

        PrintButton.IsEnabled = any && !_printCooldown;
        if (!any)
        {
            Summary.Text = _files.Count == 0 ? "Add a PDF to print." : "None of the files can be printed.";
        }
        else
        {
            string what = ready.Count == 1 ? ready[0].Name : $"{ready.Count} PDFs";
            string printer = PrinterBox.SelectedItem as string ?? "(no printer)";
            string sheets = _selected switch { PrintMode.SingleA4 => single, PrintMode.DuplexA4 => duplex, _ => booklet };
            string copies = int.TryParse(CopiesBox.Text.Trim(), out int c) && c > 1 ? $"{c} copies" : "1 copy";
            string extras = (string.IsNullOrWhiteSpace(PagesBox.Text) ? "" : $" · pages {PagesBox.Text.Trim()}")
                          + (GreyBox.IsChecked == true ? " · greyscale" : "")
                          + (ActualSizeBox.IsChecked == true ? " · actual size" : "");
            Summary.Text = $"{what}  →  {_selected.DisplayName()} on {printer}\n{sheets} · {copies}{extras}";
        }

        Title = _files.Count == 1 ? $"PDF Print – {_files[0].Name}" : "PDF Print";

        static string Sheets(int n, string unit = "sheet") => n == 1 ? $"1 {unit}" : $"{n} {unit}s";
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
        foreach (var (button, mode) in new[] { (SingleButton, PrintMode.SingleA4), (DuplexButton, PrintMode.DuplexA4), (BookletButton, PrintMode.BookletA3) })
        {
            bool on = mode == _selected;
            button.BorderBrush = on ? (System.Windows.Media.Brush)FindResource("Accent") : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xBB, 0xBB, 0xBB));
            button.BorderThickness = new Thickness(on ? 2 : 1);
            button.Background = on ? (System.Windows.Media.Brush)FindResource("AccentLight") : System.Windows.Media.Brushes.White;
        }
    }

    private void Select(PrintMode mode)
    {
        _selected = mode;
        HighlightSelected();
        Refresh();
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

    private bool _printCooldown;

    private async void Print_Click(object sender, RoutedEventArgs e)
    {
        if (!StartPrint(_selected))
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
        if (PrinterBox.SelectedItem is not string printer)
        {
            Warn("Choose a printer first (under More options).");
            OptionsExpander.IsExpanded = true;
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

        var issues = PrinterCapabilities.Query(printer).CheckFor(mode);
        if (issues.FirstOrDefault(i => i.IsBlocking) is { } blocking)
        {
            Warn(blocking.Message);
            return false;
        }
        bool ignoreWarnings = false;
        if (issues.Count > 0)
        {
            var answer = MessageBox.Show(this, string.Join("\n", issues.Select(i => i.Message)) + "\n\nPrint anyway?",
                "PDF Print", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes) return false;
            ignoreWarnings = true;
        }

        foreach (var f in files)
        {
            App.Queue.Enqueue(new PrintRequest
            {
                FilePath = f.Path,
                Mode = mode,
                PrinterName = printer,
                Copies = copies,
                PageRange = pages,
                Greyscale = GreyBox.IsChecked == true,
                ActualSize = ActualSizeBox.IsChecked == true,
                IgnoreWarnings = ignoreWarnings,
                OwnerPassword = f.PasswordForJob(),
            });
        }

        App.Settings.LastMode = mode;
        App.Settings.LastPrinter = printer;
        App.Settings.Save();
        return true;
    }

    private void Warn(string message) =>
        MessageBox.Show(this, message, "PDF Print", MessageBoxButton.OK, MessageBoxImage.Warning);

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
        if (PrinterBox.SelectedItem is string p && IsLoaded)
        {
            App.Settings.LastPrinter = p;
            App.Settings.Save();
            Refresh();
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
