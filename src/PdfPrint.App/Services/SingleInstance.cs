using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using PdfPrint.Core.Cli;
using PdfPrint.Core.Logging;

namespace PdfPrint.App.Services;

/// <summary>
/// Explorer starts one process per selected file. The first process owns a mutex and listens on a
/// named pipe; later ones forward their parsed command line to it and exit.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private static readonly string Id = "PdfPrint-" + (WindowsIdentity.GetCurrent().User?.Value ?? Environment.UserName);

    private readonly Mutex _mutex;
    private readonly CancellationTokenSource _stop = new();

    public bool IsFirst { get; private set; }

    public SingleInstance()
    {
        _mutex = new Mutex(initiallyOwned: true, @"Local\" + Id, out bool createdNew);
        IsFirst = createdNew;
    }

    /// <summary>Sends options to the running instance. Returns false if it couldn't be reached.</summary>
    public bool TryForward(CommandLineOptions options)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", Id, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(TimeSpan.FromSeconds(10));
            // Windows only lets the program the user just started come to the front; pass that on.
            AllowSetForegroundWindow(AnyProcess);
            using var writer = new StreamWriter(client);
            writer.Write(JsonSerializer.Serialize(options));
            writer.Flush();
            Log.Info($"Forwarded {options.Files.Count} file(s) to running instance");
            return true;
        }
        catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Couldn't reach the running instance: {ex.Message}");
            // The other instance may have just exited; try to take over.
            try { IsFirst = _mutex.WaitOne(0); }
            catch (AbandonedMutexException) { IsFirst = true; }
            return false;
        }
    }

    private const int AnyProcess = -1;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);

    public void StartServer(Action<CommandLineOptions> onRequest)
    {
        if (!IsFirst) return;
        _ = Task.Run(async () =>
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    await using var server = new NamedPipeServerStream(Id, PipeDirection.In,
                        NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync(_stop.Token);
                    using var reader = new StreamReader(server);
                    string json = await reader.ReadToEndAsync(_stop.Token);
                    var options = JsonSerializer.Deserialize<CommandLineOptions>(json);
                    if (options is not null)
                        onRequest(options);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Log.Error("Single-instance pipe error", ex);
                }
            }
        });
    }

    public void Dispose()
    {
        _stop.Cancel();
        if (IsFirst)
        {
            try { _mutex.ReleaseMutex(); } catch (ApplicationException) { /* not owned */ }
        }
        _mutex.Dispose();
    }
}
