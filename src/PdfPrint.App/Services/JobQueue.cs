using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using PdfPrint.Core;
using PdfPrint.Core.Logging;
using PdfPrint.Core.Printing;
using PdfPrint.Core.Settings;

namespace PdfPrint.App.Services;

public enum JobState { Queued, Printing, Done, Failed }

public sealed class PrintJob(PrintRequest request) : INotifyPropertyChanged
{
    private JobState _state = JobState.Queued;
    private string _status = "Waiting…";

    public PrintRequest Request { get; } = request;
    public string FileName => Path.GetFileName(Request.FilePath);
    public string ModeName => Request.Mode.DisplayName();

    public JobState State { get => _state; set => Set(ref _state, value); }
    public string Status { get => _status; set => Set(ref _status, value); }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

/// <summary>
/// Prints jobs one at a time on a dedicated STA thread (some drivers expect STA).
/// All collection and job updates happen on the UI dispatcher.
/// </summary>
public sealed class JobQueue(AppSettings settings, Dispatcher dispatcher)
{
    private readonly Queue<PrintJob> _pending = new();
    private readonly Lock _gate = new();
    private bool _running;

    public ObservableCollection<PrintJob> Jobs { get; } = [];

    public bool IsBusy { get { lock (_gate) return _running; } }

    /// <summary>Raised on the UI thread when the queue drains.</summary>
    public event EventHandler? Idle;

    /// <summary>Raised on the UI thread when a job is added.</summary>
    public event EventHandler? JobAdded;

    public PrintJob Enqueue(PrintRequest request)
    {
        var job = new PrintJob(request);
        Jobs.Add(job);
        JobAdded?.Invoke(this, EventArgs.Empty);

        lock (_gate)
        {
            _pending.Enqueue(job);
            if (_running) return job;
            _running = true;
        }

        var thread = new Thread(Worker) { IsBackground = false, Name = "PdfPrint worker" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return job;
    }

    public void ClearFinished()
    {
        foreach (var j in Jobs.Where(j => j.State is JobState.Done or JobState.Failed).ToList())
            Jobs.Remove(j);
    }

    private void Worker()
    {
        while (true)
        {
            PrintJob job;
            lock (_gate)
            {
                if (_pending.Count == 0)
                {
                    _running = false;
                    break;
                }
                job = _pending.Dequeue();
            }

            Ui(() => { job.State = JobState.Printing; job.Status = "Preparing…"; });
            try
            {
                var progress = new Progress(p => Ui(() => job.Status = p.Message));
                var result = PdfPrinter.Print(job.Request, settings, progress);
                string sheets = result.Sheets == 1 ? "1 sheet" : $"{result.Sheets} sheets";
                string warn = result.Warnings.Count > 0 ? $" ({result.Warnings[0]})" : "";
                Ui(() => { job.State = JobState.Done; job.Status = $"Sent to printer: {sheets}{warn}"; });
            }
            catch (PrintException ex)
            {
                Log.Warn($"Job failed: {ex.Message}");
                Ui(() => { job.State = JobState.Failed; job.Status = ex.Message; });
            }
            catch (Exception ex)
            {
                Log.Error("Unexpected error while printing", ex);
                Ui(() => { job.State = JobState.Failed; job.Status = $"Unexpected error: {ex.Message}"; });
            }
            finally
            {
                // The job stays in the list after printing; the password shouldn't.
                job.Request.OwnerPassword?.Clear();
            }
        }

        Ui(() => Idle?.Invoke(this, EventArgs.Empty));
    }

    private void Ui(Action action) => dispatcher.BeginInvoke(action);

    private sealed class Progress(Action<PrintProgress> report) : IProgress<PrintProgress>
    {
        public void Report(PrintProgress value) => report(value);
    }
}
