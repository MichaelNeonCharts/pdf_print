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
│  │  ├─ Imposition/            # BookletImposer (pure ordering), PrintPlanner (→ SheetSides), SheetCounter (big-job limit)
│  │  ├─ Layout/                # PageLayout: slots, fit/rotate/centre, hard-margin handling
│  │  ├─ PageRanges/            # "1-4,7" parser
│  │  ├─ Pdf/                   # PdfiumNative (P/Invoke), PdfDocument
│  │  ├─ Reading/               # viewer logic: page positions, columns, vertical text, Page Down stops
│  │  ├─ Printers/              # PrinterCapabilities, PrinterDiscovery
│  │  ├─ Printing/              # PdfPrinter (entry point), SheetPrintDocument, PrintSettingsFactory
│  │  ├─ Settings/              # AppSettings (JSON)
│  │  └─ Logging/               # Log (file)
│  ├─ PdfPrint.Android/          # view-only app for Android, see below
│  └─ PdfPrint.App/             # WPF exe "PdfPrint.exe"
│     ├─ App.xaml(.cs)          # startup: parse CLI → register / forward / window / direct print
│     ├─ MainWindow             # file list, drag and drop, mode buttons, options, job list
│     ├─ ViewerWindow           # shows one PDF; PageCanvas draws the pages
│     ├─ PasswordWindow         # owner password for print-blocked PDFs
│     ├─ ProgressWindow         # small pop-up for right-click printing
│     └─ Services/              # SingleInstance (mutex + pipe), JobQueue (STA worker), DirectPrint (right-click jobs), ShellRegistration
├─ tests/PdfPrint.Core.Tests/
├─ tests/PdfPrint.App.Tests/    # opens real windows on an STA thread; never prints
├─ samples/                     # numbered test PDFs for real-printer checks
├─ installer/                   # PdfPrint.iss, the Inno Setup script
└─ scripts/                     # install.ps1 / uninstall.ps1 (developers), build-setup.ps1, test-setup.ps1 (CI)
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

Booklet imposition happens at render time: each booklet side is one landscape printed page (A3 or A4) with two source pages drawn into the left and right halves. There's no intermediate PDF.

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

## Viewer

```
PdfDocument ─► PageCanvas        draws the visible part of each page (RenderPart), off the UI thread
     │
     └─► PageAnalyser            one small picture per page, analysed when needed and remembered
           ├─ ColumnFinder          white gaps → blocks in reading order
           ├─ SpreadFinder          scan of an open book → one column per side, blank sides left out
           └─ VerticalTextFinder    character order or look of the page → tiers and lines (beta)
                 └─► ReadingStops   window size + blocks → list of Page Down positions
```

- Columns and lines are found in the **picture** of the page, so scans work and no text layer is needed. The PDF's own character order is only used to tell vertical text from horizontal, because a table can look like upright lines.
- Scans have dirt and dark spines, so specks are dropped first and a book's gutter only has to be much emptier than the text beside it. A page of diagrams can't be told from a landscape table by itself, so it counts as a spread only if the pages around it are.
- Page Down walks a list of stops and Page Up walks the same list backwards, so they always mirror each other.
- Only what's in or near the window is rendered, so a large zoom needs no more memory than the window.
- **Print blocks**: `PdfDocument.CanPrint` is PDFium's permission bit. Opening with the owner password (`PdfPassword`) grants every permission. `PdfPrinter` checks `CanPrint` for each job, so the window can't skip it. `PdfPassword` hides its value from `ToString` and JSON, each job gets its own copy, and the copy is cleared when the job ends.

## Android viewer

`src/PdfPrint.Android` is a small .NET for Android app (no MAUI, no AndroidX). It compiles the same source files as the Windows app from `Core/Reading` and `Core/Pdf`, with the same PDFium version, so both apps find the same columns and lines.

```
MainActivity ─► file chooser ─► ViewerActivity ◄─ a PDF tapped in another app
                                    ├─ Reader     position, zoom, modes and steps, in dp; nothing from Android in it
                                    └─ PageView   draws the pages and turns touches into moves
```

- `Reader` does what `ViewerWindow` and `PageCanvas` do on Windows. It has its own tests in `tests/PdfPrint.Android.Tests`, which run on any computer.
- When the screen changes shape, `Reader` picks the last step that starts at or before the place being read, so nothing is skipped, and remembers that place, so turning back gives the same step.
- The PDF is copied to the app's cache, read into memory, and the copy is deleted.
- Neither Android project is in `PdfPrint.slnx`, so building the Windows app doesn't need the Android workload.
- `scripts/test-android.py` uses the installed app on an emulator like a person would: file chooser, taps, volume buttons, pinch, rotation. The *Android* workflow runs it on the oldest supported Android (7.0, API 24) and a current one.
- The build signs with a throwaway key. A key for sharing the app is the owner's to make and must never be committed.

## Key components

- **`PrintSettingsFactory`**: the only place that maps mode to paper, orientation and duplex. Duplex: `Vertical` = long edge (A4 duplex), `Horizontal` = short edge (both booklets).
- **`PrinterCapabilities.Check(mode)`**: *yes*, *no* with a reason, or *unsure* with a note, for a layout on a printer. *No* greys the layout out in the window and makes `PdfPrinter` refuse; *unsure* is allowed. `Nearest(mode)` picks the stand-in when the usual layout isn't available. The query runs off the UI thread, because network drivers can be slow.
- **`SheetCounter`**: sheets of paper per layout, and the limit above which a job needs a second confirmation. The window asks before queueing; `DirectPrint` does the same for right-click and command-line jobs, after gathering files that arrive one process at a time.
- **`SingleInstance`**: a named mutex plus a named pipe `PdfPrint-{user SID}` (current-user only). Later processes forward their parsed `CommandLineOptions` as JSON and exit, so selecting several files in Explorer gives one queue.
- **`JobQueue`**: prints jobs one at a time on a dedicated STA thread and updates the UI through the dispatcher. The app exits when no window is open and the queue is idle.
- **`ShellRegistration`**: HKCU only. See [shell-integration.md](shell-integration.md).

## Testing

- Unit tests: booklet ordering invariants, layout geometry, page ranges, CLI parsing.
- Integration tests (`Category=Integration`) print generated grey-level PDFs through **Microsoft Print to PDF** to a file. They then render the result with PDFium and identify each page by its grey value, which checks page order, blanks, A3/A4 size and rotation. They are skipped silently if that driver is missing.
- Viewer tests (`PdfPrint.App.Tests`) open real windows with the PDFs in `samples/`, press keys and check the position. Set `PDFPRINT_SCREENSHOTS` to a folder to save pictures of the window.
- `scripts/test-setup.ps1` installs, starts, upgrades and removes the setup version on the CI machine, including over a copy from `install.ps1`.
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
| D9 | 2026-12-27 | The viewer draws with the PDFium we already ship: no new dependency, and the screen matches the print |
| D10 | 2026-12-27 | A print block is lifted only by the owner password, never bypassed |
| D11 | 2026-12-27 | Vertical text starts with whole lines fitted to the window. If only part of a line fits, every line needs its own trip down (56 presses for a 28-line page), so that only happens when the user zooms in |
| D12 | 2026-12-27 | Replaced *Print anyway?* with greyed-out layouts. A driver that doesn't answer blocks nothing, and one that wrongly says "no duplex" is fixed in the printer's properties |
| D13 | 2026-12-27 | The limit for the second confirmation (4 sheets) is a constant, not a setting |
| D14 | 2026-12-27 | MIT licence. Notices for PDFium and .NET are copied from the packages into `THIRD-PARTY-NOTICES.txt` and shipped with the app |
| D15 | 2026-12-27 | Setup file made with Inno Setup 6 (free, permissive licence, already on the GitHub runner). Not signed, so it uses the classic right-click menu instead of asking people to trust our certificate |
| D16 | 2026-12-27 | Renamed to "PDF View/Print" for users only. Internal names stay `PdfPrint`, so an upgrade replaces the old program, menu and package instead of adding a second one |
| D17 | 2026-12-27 | Instructions ship as one HTML file with the pictures inside: it opens on any Windows PC, without internet or a PDF reader |
| D18 | 2026-12-28 | The Android viewer is a second C# app in this repo that compiles the shared source files, instead of a Kotlin rewrite of the column and vertical text code. The shared files are linked, not moved to a library, so the Windows projects stay as they were |
