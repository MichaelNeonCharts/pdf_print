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

        HighlightLastMode();
        Refresh();
    }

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

    private void Refresh()
    {
        DropHint.Visibility = _files.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RemoveButton.IsEnabled = FileList.SelectedItem is not null;
        Preview.Source = (FileList.SelectedItem as FileEntry)?.Thumbnail;

        var ready = _files.Where(f => f.IsOk).ToList();
        bool any = ready.Count > 0;
        SingleButton.IsEnabled = DuplexButton.IsEnabled = BookletButton.IsEnabled = any;

        int pages = ready.Sum(f => f.PageCount);
        SingleInfo.Text = any ? Sheets(pages) : "One page per sheet";
        DuplexInfo.Text = any ? Sheets(ready.Sum(f => (f.PageCount + 1) / 2)) : "Flip on long edge";
        BookletInfo.Text = any ? Sheets(ready.Sum(f => BookletImposer.SheetCount(f.PageCount)), "A3 sheet") : "Fold to an A4 booklet";

        Title = _files.Count == 1 ? $"PDF Print – {_files[0].Name}" : "PDF Print";

        static string Sheets(int n, string unit = "sheet") => n == 1 ? $"1 {unit}" : $"{n} {unit}s";
    }

    private void HighlightLastMode()
    {
        var last = App.Settings.LastMode;
        foreach (var (button, mode) in new[] { (SingleButton, PrintMode.SingleA4), (DuplexButton, PrintMode.DuplexA4), (BookletButton, PrintMode.BookletA3) })
        {
            bool isLast = mode == last;
            button.BorderBrush = isLast ? (System.Windows.Media.Brush)FindResource("Accent") : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xBB, 0xBB, 0xBB));
            button.BorderThickness = new Thickness(isLast ? 2 : 1);
            button.Background = isLast ? (System.Windows.Media.Brush)FindResource("AccentLight") : System.Windows.Media.Brushes.White;
        }
    }

    private void UpdateJobsVisibility() =>
        JobsPanel.Visibility = App.Queue.Jobs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    // ---- Printing -------------------------------------------------------

    private void Single_Click(object sender, RoutedEventArgs e) => StartPrint(PrintMode.SingleA4);
    private void Duplex_Click(object sender, RoutedEventArgs e) => StartPrint(PrintMode.DuplexA4);
    private void Booklet_Click(object sender, RoutedEventArgs e) => StartPrint(PrintMode.BookletA3);

    private void StartPrint(PrintMode mode)
    {
        if (PrinterBox.SelectedItem is not string printer)
        {
            Warn("Choose a printer first (under More options).");
            OptionsExpander.IsExpanded = true;
            return;
        }

        if (!int.TryParse(CopiesBox.Text.Trim(), out int copies) || copies < 1 || copies > 999)
        {
            Warn("Copies must be a number from 1 to 999.");
            OptionsExpander.IsExpanded = true;
            CopiesBox.Focus();
            return;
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
                    return;
                }
            }
        }

        var issues = PrinterCapabilities.Query(printer).CheckFor(mode);
        if (issues.FirstOrDefault(i => i.IsBlocking) is { } blocking)
        {
            Warn(blocking.Message);
            return;
        }
        bool ignoreWarnings = false;
        if (issues.Count > 0)
        {
            var answer = MessageBox.Show(this, string.Join("\n", issues.Select(i => i.Message)) + "\n\nPrint anyway?",
                "PDF Print", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (answer != MessageBoxResult.Yes) return;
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
            });
        }

        App.Settings.LastMode = mode;
        App.Settings.LastPrinter = printer;
        App.Settings.Save();
        HighlightLastMode();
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

    private void Clear_Click(object sender, RoutedEventArgs e) => _files.Clear();

    private void RemoveSelected()
    {
        if (FileList.SelectedItem is FileEntry f)
        {
            int index = FileList.SelectedIndex;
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
