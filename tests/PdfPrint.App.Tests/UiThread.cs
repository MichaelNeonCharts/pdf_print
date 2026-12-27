using System.Drawing.Printing;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PdfPrint.App.Services;
using PdfPrint.Core;
using PdfPrint.Core.Printers;
using PdfPrint.Core.Printing;
using PdfPrint.Core.Settings;

namespace PdfPrint.App.Tests;

[CollectionDefinition("UI")]
public class UiCollection : ICollectionFixture<UiThread>;

/// <summary>
/// One STA thread with a running dispatcher, shared by all window tests. Nothing here prints, asks a
/// real printer or saves settings: <see cref="Reset"/> replaces all of that.
/// </summary>
public sealed class UiThread : IDisposable
{
    private readonly Thread _thread;
    private Dispatcher _dispatcher = null!;

    public UiThread()
    {
        var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            var app = new App();
            app.InitializeComponent(); // resources only; OnStartup isn't run
            _dispatcher = Dispatcher.CurrentDispatcher;
            App.Queue = new JobQueue(new AppSettings(), _dispatcher);
            Reset();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(_dispatcher));
            ready.Set();
            Dispatcher.Run();
        }) { IsBackground = true };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
    }

    public async Task Run(Func<Task> test) => await await _dispatcher.InvokeAsync(() =>
    {
        Reset();
        return test();
    });

    internal const string Office = "Office A3 duplex", Desk = "Desk A4 duplex", Label = "Old A4 one-sided", Silent = "Silent driver", Letter = "Letter only";

    /// <summary>What the windows tried to print and ask.</summary>
    internal static readonly List<PrintRequest> Printed = [];
    internal static readonly List<string> Questions = [];
    internal static readonly List<string> Opened = [];
    internal static bool Answer;

    private static void Reset()
    {
        Printed.Clear();
        Questions.Clear();
        Answer = false;
        App.Settings.LastPrinter = null;
        App.Settings.LastMode = PrintMode.DuplexA4;
        App.SaveSettings = () => { };
        App.OpenDocument = Opened.Add;
        Opened.Clear();
        App.Enqueue = Printed.Add;
        App.Confirm = (_, question) => { Questions.Add(question); return Answer; };
        App.ListPrinters = () => [Desk, Label, Letter, Office, Silent];
        App.DefaultPrinter = () => Office;
        App.QueryPrinter = name => Task.FromResult(Fake(name));
    }

    internal static PrinterCapabilities Fake(string name)
    {
        PaperSize a4 = new("A4", 827, 1169), a3 = new("A3", 1169, 1654);
        return name switch
        {
            Office => new() { Name = name, IsValid = true, CanDuplex = true, KnowsPaper = true, A4 = a4, A3 = a3 },
            Desk => new() { Name = name, IsValid = true, CanDuplex = true, KnowsPaper = true, A4 = a4 },
            Label => new() { Name = name, IsValid = true, CanDuplex = false, KnowsPaper = true, A4 = a4 },
            Letter => new() { Name = name, IsValid = true, CanDuplex = true, KnowsPaper = true },
            _ => PrinterCapabilities.Unknown(name),
        };
    }

    /// <summary>Saves a picture of a window's contents if PDFPRINT_SCREENSHOTS is set.</summary>
    internal static void Picture(Window window, string name, int margin = 16)
    {
        if (Environment.GetEnvironmentVariable("PDFPRINT_SCREENSHOTS") is not { Length: > 0 } dir)
            return;
        var root = (FrameworkElement)window.Content;
        var target = new RenderTargetBitmap((int)root.ActualWidth + 2 * margin, (int)root.ActualHeight + 2 * margin, 96, 96, PixelFormats.Pbgra32);
        target.Render(root);
        Directory.CreateDirectory(dir);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(target));
        using var file = File.Create(Path.Combine(dir, name + ".png"));
        encoder.Save(file);
    }

    public static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "samples", name);

    /// <summary>Lets layout and rendering finish.</summary>
    public static async Task Settle() => await Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);

    public static async Task Until(Func<bool> condition, string what)
    {
        for (int i = 0; i < 400; i++)
        {
            await Settle();
            if (condition())
                return;
            await Task.Delay(25);
        }
        Assert.Fail($"Timed out waiting until {what}.");
    }

    public void Dispose() => _dispatcher.InvokeShutdown();
}
