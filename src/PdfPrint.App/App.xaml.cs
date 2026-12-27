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
    private SingleInstance? _instance;
    private MainWindow? _main;
    private ProgressWindow? _progress;
    private readonly Dictionary<string, ViewerWindow> _viewers = new(StringComparer.OrdinalIgnoreCase);

    internal static AppSettings Settings { get; private set; } = new();
    internal static JobQueue Queue { get; set; } = null!;
    internal static new App Current => (App)Application.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unhandled UI exception", args.Exception);
            MessageBox.Show(args.Exception.Message, "PDF Print", MessageBoxButton.OK, MessageBoxImage.Error);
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
            MessageBox.Show($"{ex.Message}\n\n{CommandLineOptions.Usage}", "PDF Print", MessageBoxButton.OK, MessageBoxImage.Warning);
            Shutdown(2);
            return;
        }

        switch (options.Action)
        {
            case CliAction.Help:
                MessageBox.Show(CommandLineOptions.Usage, "PDF Print");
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
                MessageBox.Show("No printers are installed.", "PDF Print", MessageBoxButton.OK, MessageBoxImage.Error);
                ExitIfIdle();
                return;
            }

            foreach (var file in o.Files)
            {
                Queue.Enqueue(new PrintRequest
                {
                    FilePath = file,
                    Mode = mode,
                    PrinterName = printer,
                    Copies = o.Copies,
                    PageRange = o.Pages,
                    Greyscale = o.Greyscale,
                    ActualSize = o.ActualSize,
                });
            }

            if (_main is { IsVisible: true })
                _main.Activate();
            else
                ShowProgress();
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

    /// <summary>Quit once no window is open and nothing is printing.</summary>
    internal void ExitIfIdle()
    {
        if (_main is null && _progress is null && _viewers.Count == 0 && !Queue.IsBusy)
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
                        "Added 'PDF Print' to the right-click menu for PDF files.\n\n" +
                        "On Windows 11 it's under 'Show more options' (or Shift+F10).",
                        "PDF Print", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                ShellRegistration.Unregister();
                if (!o.Quiet)
                    MessageBox.Show("Removed PDF Print from the right-click menu.", "PDF Print");
            }
        }
        catch (Exception ex)
        {
            Log.Error("Registration failed", ex);
            MessageBox.Show($"Couldn't update the right-click menu: {ex.Message}", "PDF Print", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}

