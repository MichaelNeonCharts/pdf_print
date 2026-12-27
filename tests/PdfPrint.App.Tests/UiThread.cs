using System.IO;
using System.Windows;
using System.Windows.Threading;
using PdfPrint.App.Services;
using PdfPrint.Core.Settings;

namespace PdfPrint.App.Tests;

[CollectionDefinition("UI")]
public class UiCollection : ICollectionFixture<UiThread>;

/// <summary>One STA thread with a running dispatcher, shared by all window tests. Nothing here prints.</summary>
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
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(_dispatcher));
            ready.Set();
            Dispatcher.Run();
        }) { IsBackground = true };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
    }

    public async Task Run(Func<Task> test) => await await _dispatcher.InvokeAsync(test);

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
