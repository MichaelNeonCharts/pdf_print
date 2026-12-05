# Architecture

## Stack

| Concern | Choice | Why |
|---------|--------|-----|
| Language / runtime | C# 13, **.NET 10** (LTS) | Native Windows printing APIs, easy single-file publish |
| UI | **WPF** | Mature drag-and-drop, good DPI handling, no extra runtime |
| PDF rendering | **PDFium** via `PDFtoImage` / `bblanchon.PDFium.Win32` (BSD/Apache, MIT wrapper) | Same engine as Chrome/Edge, so output matches what the user sees |
| PDF imposition (booklet) | **PDFsharp 6** (MIT) | Places source pages as vector XObjects (`XPdfForm`) on new A3 pages, so quality is unchanged |
| Printing | `System.Drawing.Printing.PrintDocument` (GDI) | Direct control of `PaperSize`, `Landscape`, `Duplex`, `PaperSource` per job |
| Tests | xUnit + FluentAssertions | |

Rejected: iText / MuPDF / Ghostscript (AGPL/GPL); `Windows.Data.Pdf` (bitmap only, weaker API); shelling out to Acrobat/SumatraPDF (no reliable duplex/tray control, external dependency).

## Solution layout

```
pdf_print/
├─ PdfPrint.slnx
├─ src/
│  ├─ PdfPrint.Core/          # no UI dependencies
│  │  ├─ Imposition/          # BookletImposer (page order), ImposedDocumentBuilder (PDFsharp)
│  │  ├─ Printing/            # PrintJob, PrintMode, PrintSettingsFactory, PdfiumPrintDocument
│  │  ├─ Printers/            # PrinterCapabilities (A3? duplex? trays), printer discovery
│  │  ├─ PageRanges/          # "1-4,7" parser
│  │  └─ Settings/            # AppSettings (JSON)
│  ├─ PdfPrint.App/           # WPF exe: window, CLI parsing, single-instance, shell registration
│  └─ PdfPrint.Shell/         # (phase 2) IExplorerCommand for the Windows 11 top-level menu
└─ tests/
   └─ PdfPrint.Core.Tests/
```

## Print pipeline

```
input.pdf
  │  apply page range (R5)
  ▼
[mode = booklet?] ──yes──► ImposedDocumentBuilder → temp A3 PDF (2-up, padded, ordered)
  │ no                                              │
  ▼                                                 ▼
PdfiumPrintDocument (PrintDocument subclass)
  • PrinterSettings: printer, copies, collate, Duplex
  • PageSettings:    PaperSize A4|A3, Landscape, colour
  • PrintPage:       render page N via PDFium into e.Graphics (fit/rotate/centre)
  ▼
Windows spooler → OKI C811
```

Booklet mode builds a real intermediate PDF instead of placing pages in the `PrintPage` handler. That intermediate file can be:
- previewed in the UI,
- saved (*Save booklet PDF…*) for printing elsewhere,
- tested by checking its page geometry without a printer.

### Rendering to the printer: open spike

Two options, to be decided in phase 1 (spike S1):

1. **PDFium → printer HDC** (`FPDF_RenderPage` with the `Graphics.GetHdc()` handle). Vector-quality output and small spool files. Needs direct P/Invoke to PDFium.
2. **PDFium → bitmap at 600 dpi → `Graphics.DrawImage`**. Simple and robust, but large spool files (an A3 page at 600 dpi is about 140 MB uncompressed). Render one page at a time and dispose promptly.

Start with (2) for correctness, measure, then try (1).

## Key components

- **`PrintMode`**: `SingleA4 | DuplexA4 | BookletA3`.
- **`PrintSettingsFactory`**: maps `PrintMode` plus `PrinterCapabilities` to `PrinterSettings`/`PageSettings`. Picks the A3/A4 `PaperSize` by `Kind`, not by name. Contains the duplex mapping, so this is the single place the long/short-edge rule lives.
- **`BookletImposer`**: pure function `int pageCount → IReadOnlyList<SheetSide>`; each side has `LeftPage`/`RightPage` (1-based, or `null` for a blank).
- **`SingleInstanceHost`** (App): named mutex plus a named pipe `PdfPrint-{user SID}`. A second process sends its args to the first and exits, so a multi-select in Explorer becomes one queue.
- **`ShellRegistration`** (App): writes and removes HKCU keys. See [shell-integration.md](shell-integration.md).
- **`IPrintSink`**: abstraction over "send `PrintDocument` to spooler" so tests can capture output.

## Error handling

- All failures surface as a plain-English message in the window (or a toast in `--mode` direct-print), plus full details in the log.
- Temp files go in `%TEMP%\PdfPrint\` and are deleted after spooling; stale ones (more than a day old) are purged on start-up.

## Decisions log

| # | Date | Decision |
|---|------|----------|
| D1 | 2026-12-05 | C#/.NET 10/WPF; permissive-licence libraries only |
| D2 | 2026-12-05 | Booklet via intermediate imposed PDF (PDFsharp), not driver booklet features, so it works on any A3 duplex printer |
| D3 | 2026-12-05 | Classic HKCU context-menu verbs first; Windows 11 top-level menu (sparse package) deferred |
