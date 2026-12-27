using System.IO;
using System.Windows;
using PdfPrint.App.Services;
using PdfPrint.Core;
using PdfPrint.Core.Cli;
using PdfPrint.Core.Logging;
using PdfPrint.Core.Printers;
using PdfPrint.Core.Printing;
using PdfPrint.Core.Settings;

namespace PdfPrint.App;

public partial class App : Application
{
    /// <summary>
    /// What people see. File and shortcut names can't have a slash, so there it's "PDF View and Print".
    /// Everything internal (program, folder, settings, registry keys, package) is still called PdfPrint,
    /// so that new versions replace old ones.
    /// </summary>
    internal const string AppName = "PDF View/Print";

    private SingleInstance? _instance;
    private MainWindow? _main;
    private ProgressWindow? _progress;
    private readonly Dictionary<string, ViewerWindow> _viewers = new(StringComparer.OrdinalIgnoreCase);

    internal static AppSettings Settings { get; private set; } = new();
    internal static JobQueue Queue { get; set; } = null!;
    private DirectPrint _direct = null!;

    // Everything the windows need from the computer. Tests swap these, so that they never print,
    // ask a real printer or touch the user's settings.
    internal static Func<IReadOnlyList<string>> ListPrinters { get; set; } = PrinterDiscovery.InstalledPrinters;
    internal static Func<string?> DefaultPrinter { get; set; } = PrinterDiscovery.DefaultPrinter;
    internal static Func<string, Task<PrinterCapabilities>> QueryPrinter { get; set; } = name => Task.Run(() => PrinterCapabilities.Query(name));
    internal static Action<PrintRequest> Enqueue { get; set; } = r => Queue.Enqueue(r);
    internal static Action<string> OpenDocument { get; set; } = path =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true })?.Dispose();
    internal static Action SaveSettings { get; set; } = () => Settings.Save();

    /// <summary>Asks a yes-or-no question. "No" is the default, so pressing Enter twice can't print a big job.</summary>
    internal static Func<Window?, string, bool> Confirm { get; set; } = (owner, question) =>
        (owner is null
            ? MessageBox.Show(question, AppName, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
            : MessageBox.Show(owner, question, AppName, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No))
        == MessageBoxResult.Yes;

    internal static new App Current => (App)Application.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unhandled UI exception", args.Exception);
            MessageBox.Show(args.Exception.Message, AppName, MessageBoxButton.OK, MessageBoxImage.Error);
            args.Handled = true;
        };

        Log.Info($"Start: {string.Join(' ', e.Args.Select(a => $"\"{a}\""))}");

        CommandLineOptions options;
        try
        {
            options = CommandLineOptions.Parse(e.Args);
        }
        catch (ArgumentException ex)
        {
            MessageBox.Show($"{ex.Message}\n\n{CommandLineOptions.Usage}", AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(2);
            return;
        }

        switch (options.Action)
        {
            case CliAction.Help:
                MessageBox.Show(CommandLineOptions.Usage, AppName);
                Shutdown();
                return;
            case CliAction.Register:
            case CliAction.Unregister:
                RunRegistration(options);
                Shutdown();
                return;
        }

        _instance = new SingleInstance();
        if (!_instance.IsFirst && _instance.TryForward(options))
        {
            Shutdown();
            return;
        }

        Settings = AppSettings.Load();
        Queue = new JobQueue(Settings, Dispatcher);
        Queue.Idle += (_, _) => ExitIfIdle();
        _direct = new DirectPrint(DirectPrint.CountSheetsAsync, AskAboutDirectPrint, r => Enqueue(r), TimeSpan.FromSeconds(1));
        _direct.Finished += (_, _) =>
        {
            _progress?.Settle();
            ExitIfIdle();
        };
        _instance.StartServer(o => Dispatcher.BeginInvoke(() => Handle(o)));

        Handle(options);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _instance?.Dispose();
        Log.Info("Exit");
        base.OnExit(e);
    }

    private void Handle(CommandLineOptions o)
    {
        if (o.Action == CliAction.Print && o.Mode is { } mode)
        {
            string? printer = o.Printer ?? PrinterDiscovery.ChoosePrinter(Settings.LastPrinter);
            if (printer is null)
            {
                MessageBox.Show("No printers are installed.", AppName, MessageBoxButton.OK, MessageBoxImage.Error);
                ExitIfIdle();
                return;
            }

            _ = _direct.AddAsync(o.Files.Select(file => new PrintRequest
            {
                FilePath = file,
                Mode = mode,
                PrinterName = printer,
                Copies = o.Copies,
                PageRange = o.Pages,
                Greyscale = o.Greyscale,
                ActualSize = o.ActualSize,
            }));

            if (_main is { IsVisible: true })
                _main.Activate();
            else
                ShowProgress();
            return;
        }

        if (o.Action == CliAction.View)
        {
            foreach (string file in o.Files)
                ShowViewer(file);
            return;
        }

        ShowMain(o.Files);
    }

    internal void ShowMain(IEnumerable<string>? files = null)
    {
        if (_main is null)
        {
            _main = new MainWindow();
            _main.Closed += (_, _) => { _main = null; ExitIfIdle(); };
            _main.Show();
        }
        if (_main.WindowState == WindowState.Minimized)
            _main.WindowState = WindowState.Normal;
        if (files is not null)
            _main.AddFiles(files.Where(File.Exists));
        _main.Activate();
    }

    /// <summary>Opens a PDF in its own window, or brings that window forward if it's already open.</summary>
    internal async void ShowViewer(string path)
    {
        if (_viewers.TryGetValue(path, out var open))
        {
            if (open.WindowState == WindowState.Minimized)
                open.WindowState = WindowState.Normal;
            open.Activate();
            return;
        }

        var viewer = new ViewerWindow(path, print: file =>
        {
            ShowMain();
            _main!.SelectFile(file);
        });
        _viewers.Add(path, viewer);
        viewer.Closed += (_, _) => { _viewers.Remove(path); ExitIfIdle(); };
        viewer.Show();
        if (!await viewer.LoadAsync() && _viewers.ContainsKey(path))
            viewer.Close();
    }

    private bool AskAboutDirectPrint(string question)
    {
        Window? owner = _progress ?? (Window?)_main;
        owner?.Activate();
        return Confirm(owner, question);
    }

    private void ShowProgress()
    {
        if (_progress is null)
        {
            _progress = new ProgressWindow();
            _progress.Closed += (_, _) => { _progress = null; ExitIfIdle(); };
            _progress.Show();
        }
        _progress.Activate();
    }

    internal bool IsPreparing => _direct is { IsBusy: true };

    /// <summary>Quit once no window is open and nothing is printing.</summary>
    internal void ExitIfIdle()
    {
        if (_main is null && _progress is null && _viewers.Count == 0 && !Queue.IsBusy && !IsPreparing)
            Shutdown();
    }

    private static void RunRegistration(CommandLineOptions o)
    {
        try
        {
            if (o.Action == CliAction.Register)
            {
                string exe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "PdfPrint.exe");
                ShellRegistration.Register(exe, o.ClassicMenu);
                if (!o.Quiet)
                    MessageBox.Show(
                        "Added 'PDF View/Print' to the right-click menu for PDF files.\n\n" +
                        "On Windows 11 it's under 'Show more options' (or Shift+F10).",
                        AppName, MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                ShellRegistration.Unregister();
                if (!o.Quiet)
                    MessageBox.Show("Removed PDF View/Print from the right-click menu.", AppName);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Registration failed", ex);
            MessageBox.Show($"Couldn't update the right-click menu: {ex.Message}", AppName, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}

