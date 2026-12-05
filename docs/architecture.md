# Architecture

## Stack

| Concern | Choice | Why |
|---------|--------|-----|
| Language / runtime | C#, **.NET 10** (LTS), `net10.0-windows` | Native Windows printing APIs, self-contained publish |
| UI | **WPF** | Mature drag and drop, good DPI handling, no extra runtime |
| PDF rendering | **PDFium** (`bblanchon.PDFium.Win32`, BSD/Apache) via our own small P/Invoke layer | Same engine as Chrome/Edge, so output matches what the user sees. Can draw **directly onto the printer's device context** (vector output). |
| Printing | `System.Drawing.Printing.PrintDocument` (GDI) | Direct control of `PaperSize`, `Landscape`, `Duplex`, `PaperSource` per job |
| Tests | xUnit | Includes end-to-end tests through *Microsoft Print to PDF* |

Rejected: iText / MuPDF / Ghostscript (AGPL/GPL); `Windows.Data.Pdf` (bitmap only); shelling out to Acrobat/SumatraPDF (no reliable duplex/tray control); PDFsharp for imposition (not needed, see D4).

## Solution layout

```
pdf_print/
├─ PdfPrint.slnx
├─ Directory.Build.props        # net10.0-windows, nullable, version
├─ nuget.config                 # nuget.org only (repo-local)
├─ src/
│  ├─ PdfPrint.Core/            # no UI dependencies
│  │  ├─ PrintMode.cs
│  │  ├─ Cli/                   # CommandLineOptions (parse args)
│  │  ├─ Imposition/            # BookletImposer (pure ordering), PrintPlanner (→ SheetSides)
│  │  ├─ Layout/                # PageLayout: slots, fit/rotate/centre, hard-margin handling
│  │  ├─ PageRanges/            # "1-4,7" parser
│  │  ├─ Pdf/                   # PdfiumNative (P/Invoke), PdfDocument
│  │  ├─ Printers/              # PrinterCapabilities, PrinterDiscovery
│  │  ├─ Printing/              # PdfPrinter (entry point), SheetPrintDocument, PrintSettingsFactory
│  │  ├─ Settings/              # AppSettings (JSON)
│  │  └─ Logging/               # Log (file)
│  └─ PdfPrint.App/             # WPF exe "PdfPrint.exe"
│     ├─ App.xaml(.cs)          # startup: parse CLI → register / forward / window / direct print
│     ├─ MainWindow             # file list, drag and drop, mode buttons, options, job list
│     ├─ ProgressWindow         # small pop-up for right-click printing
│     └─ Services/              # SingleInstance (mutex + pipe), JobQueue (STA worker), ShellRegistration
├─ tests/PdfPrint.Core.Tests/
├─ samples/                     # numbered test PDFs for real-printer checks
└─ scripts/                     # install.ps1 / uninstall.ps1
```

## Print pipeline

```
input.pdf
  │  PdfDocument.Open (PDFium, from memory)        → page sizes, print permission
  │  PageRange.Parse                               → zero-based page list
  │  PrintPlanner.Plan(mode, pages)                → SheetSide[] (1 slot, or 2 for booklet; null = blank)
  ▼
SheetPrintDocument : PrintDocument
  • PrinterSettings / PageSettings from PrintSettingsFactory (set once per job)
  • OnPrintPage: GetHdc → GetDeviceCaps (dpi, physical size, hard margins)
                 PageLayout.Slots + Fit → placement (device px, rotation) per slot
                 Vector:  FPDF_RenderPage(hdc, …)          (default)
                 Bitmap:  FPDF_RenderPageBitmap → DrawImage (fallback, settings.json)
  ▼
Windows spooler → printer
```

Booklet imposition happens at render time: each booklet side is one A3-landscape printed page with two source pages drawn into the left and right halves. There's no intermediate PDF.

### Measured (spike S1, Microsoft Print to PDF, 8-page booklet)

| Method | Time | Spool output |
|--------|------|--------------|
| Vector (`FPDF_RenderPage` to HDC) | ~2.9 s | 44 KB |
| Bitmap 600 dpi | ~7.9 s | 2.1 MB |

Vector is the default. Bitmap stays available (`"RenderMethod": "Bitmap"` in settings.json) in case a driver mis-renders something.

### Margins and scaling

- Each slot is inset by the printer's largest hard margin on every side (from `PHYSICALOFFSETX/Y`, `HORZRES/VERTRES`). Content is never clipped, and fronts and backs line up.
- Pages are scaled to fit and centred, keeping their aspect ratio. *Actual size* prints at 100%.
- Landscape pages in a portrait slot are turned 90° anticlockwise (top of the page to the left), as Windows and Acrobat do.

## Key components

- **`PrintSettingsFactory`**: the only place that maps mode to paper, orientation and duplex. Duplex: `Vertical` = long edge (A4 duplex), `Horizontal` = short edge (A3 booklet).
- **`PrinterCapabilities.CheckFor(mode)`**: blocking issues (no A3/A4, printer missing) versus warnings (no duplex). The window asks *Print anyway?*. Right-click printing refuses and says nothing was printed.
- **`SingleInstance`**: a named mutex plus a named pipe `PdfPrint-{user SID}` (current-user only). Later processes forward their parsed `CommandLineOptions` as JSON and exit, so selecting several files in Explorer gives one queue.
- **`JobQueue`**: prints jobs one at a time on a dedicated STA thread and updates the UI through the dispatcher. The app exits when no window is open and the queue is idle.
- **`ShellRegistration`**: HKCU only. See [shell-integration.md](shell-integration.md).

## Testing

- Unit tests: booklet ordering invariants, layout geometry, page ranges, CLI parsing.
- Integration tests (`Category=Integration`) print generated grey-level PDFs through **Microsoft Print to PDF** to a file. They then render the result with PDFium and identify each page by its grey value, which checks page order, blanks, A3/A4 size and rotation. They are skipped silently if that driver is missing.
- Real-printer checks are manual: see the test plan in [requirements.md](requirements.md) and the PDFs in `samples/`.

## Decisions log

| # | Date | Decision |
|---|------|----------|
| D1 | 2026-12-05 | C#/.NET 10/WPF; permissive-licence libraries only |
| D2 | 2026-12-05 | Booklet imposition done by us, not by driver booklet features, so it works on any A3 duplex printer |
| D3 | 2026-12-05 | Classic HKCU context-menu verbs first; Windows 11 top-level menu (sparse package) deferred |
| D4 | 2026-12-05 | Impose at render time with PDFium straight to the printer HDC (vector). Dropped PDFsharp and the intermediate PDF: fewer dependencies, PDFium handles CropBox and /Rotate correctly. "Save booklet PDF" can be done by printing to Microsoft Print to PDF. |
| D5 | 2026-12-05 | Landscape pages rotate anticlockwise into portrait slots |
| D6 | 2026-12-05 | Right-click printing never silently downgrades (e.g. no duplex): it fails with a message instead |
| D7 | 2026-12-05 | Windows 11 menu via a native C++ IExplorerCommand plus a self-signed sparse package, not a .NET in-process COM server (which would load .NET into Explorer) |
| D8 | 2026-12-05 | In the window, choosing a layout and printing are separate steps (explicit **Print** button), because one-click printing was too easy to trigger by accident |
