using System.Diagnostics;
using System.IO;
using PdfPrint.Core.Imposition;
using PdfPrint.Core.PageRanges;
using PdfPrint.Core.Pdf;
using PdfPrint.Core.Printers;
using PdfPrint.Core.Printing;

namespace PdfPrint.App.Services;

/// <summary>
/// Right-click and command-line printing. Explorer's classic menu starts one process per selected
/// file, so requests are gathered until they stop arriving; then the whole lot is counted once and,
/// if it's a big job, asked about once. Everything here runs on the UI thread.
/// </summary>
/// <param name="countSheets">Sheets of paper for a group of requests, copies included.</param>
/// <param name="confirm">Shows a question and returns true for yes.</param>
/// <param name="quiet">How long nothing new must arrive before the group is complete.</param>
internal sealed class DirectPrint(
    Func<IReadOnlyList<PrintRequest>, Task<int>> countSheets,
    Func<string, bool> confirm,
    Action<PrintRequest> enqueue,
    TimeSpan quiet)
{
    /// <summary>Files that turn up this soon after the last group are counted together with it.</summary>
    private static readonly TimeSpan SameBurst = TimeSpan.FromSeconds(5);

    private readonly List<PrintRequest> _waiting = [];
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private TimeSpan _lastArrival, _lastGroup = -SameBurst;
    private int _burstSheets;

    /// <summary>True while requests are being gathered, counted or asked about.</summary>
    public bool IsBusy { get; private set; }

    /// <summary>Raised when every request has been queued or turned down.</summary>
    public event EventHandler? Finished;

    public async Task AddAsync(IEnumerable<PrintRequest> requests)
    {
        _waiting.AddRange(requests);
        _lastArrival = _clock.Elapsed;
        if (IsBusy || _waiting.Count == 0)
            return; // the call that is already running picks these up

        IsBusy = true;
        try
        {
            while (_waiting.Count > 0)
            {
                while (_lastArrival + quiet - _clock.Elapsed is var left && left > TimeSpan.Zero)
                    await Task.Delay(left);

                var group = _waiting.ToList();
                _waiting.Clear();
                int sheets = await countSheets(group);

                // Stragglers of a large selection mustn't slip through as a small job of their own.
                if (_clock.Elapsed - _lastGroup > SameBurst)
                    _burstSheets = 0;
                int before = _burstSheets;
                _burstSheets += sheets;

                bool print = sheets == 0 || !SheetCounter.NeedsConfirmation(_burstSheets) ||
                             confirm(SheetCounter.Question(group[0].Mode, group[0].PrinterName, sheets, group.Count, group[0].Copies, before));
                _lastGroup = _clock.Elapsed;

                if (print)
                    group.ForEach(enqueue);
            }
        }
        finally
        {
            IsBusy = false;
            Finished?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Counts sheets off the UI thread. A request that can't be printed counts as 0: its job fails
    /// with its own message, so there is nothing to ask about.
    /// </summary>
    public static Task<int> CountSheetsAsync(IReadOnlyList<PrintRequest> requests) => Task.Run(() =>
    {
        var printers = new Dictionary<string, PrinterCapabilities>(StringComparer.OrdinalIgnoreCase);
        int total = 0;
        foreach (var r in requests)
        {
            if (!printers.TryGetValue(r.PrinterName, out var caps))
                printers.Add(r.PrinterName, caps = PrinterCapabilities.Query(r.PrinterName));
            if (caps.Check(r.Mode).Support == LayoutSupport.No)
                continue;
            try
            {
                using var pdf = PdfDocument.Open(r.FilePath);
                if (pdf.CanPrint)
                    total += SheetCounter.Sheets(r.Mode, PageRange.Parse(r.PageRange, pdf.PageCount).Count) * r.Copies;
            }
            catch (Exception ex) when (ex is PdfLoadException or FormatException or IOException or UnauthorizedAccessException)
            {
                // The job itself reports this.
            }
        }
        return total;
    });
}
