using System.Windows;
using System.Windows.Threading;
using PdfPrint.App.Services;

namespace PdfPrint.App;

/// <summary>
/// Small always-on-top window for right-click (direct) printing. Closes itself a few seconds
/// after everything succeeds; stays open if anything failed.
/// </summary>
public partial class ProgressWindow : Window
{
    private readonly DispatcherTimer _autoClose = new() { Interval = TimeSpan.FromSeconds(4) };

    public ProgressWindow()
    {
        InitializeComponent();
        JobList.ItemsSource = App.Queue.Jobs;

        App.Queue.Idle += OnIdle;
        App.Queue.JobAdded += OnJobAdded;
        _autoClose.Tick += (_, _) =>
        {
            _autoClose.Stop();
            if (!App.Queue.IsBusy && !AnyFailed())
                Close();
        };

        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - ActualWidth - 16;
            Top = area.Bottom - ActualHeight - 16;
        };
        SizeChanged += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            Top = area.Bottom - ActualHeight - 16;
        };
        Closed += (_, _) =>
        {
            App.Queue.Idle -= OnIdle;
            App.Queue.JobAdded -= OnJobAdded;
            _autoClose.Stop();
            App.Queue.ClearFinished();
        };
    }

    private bool AnyFailed() => App.Queue.Jobs.Any(j => j.State == JobState.Failed);

    private void OnJobAdded(object? sender, EventArgs e)
    {
        _autoClose.Stop();
        Heading.Text = "Printing…";
    }

    private void OnIdle(object? sender, EventArgs e)
    {
        if (AnyFailed())
        {
            Heading.Text = "Something went wrong";
            Topmost = false;
            Activate();
        }
        else
        {
            Heading.Text = "Done";
            _autoClose.Start();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void OpenMain_Click(object sender, RoutedEventArgs e)
    {
        var files = App.Queue.Jobs.Select(j => j.Request.FilePath).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        App.Current.ShowMain(files);
        Close();
    }
}
