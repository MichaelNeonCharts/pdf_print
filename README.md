# PDF Print

A small Windows desktop application for printing PDFs in one of three fixed layouts, tuned for the **OKI C811dn** (and similar A3 duplex colour lasers).

| Mode | Paper | Duplex | Result |
|------|-------|--------|--------|
| **Single-sided A4** | A4 portrait | Off | One PDF page per sheet |
| **Double-sided A4** | A4 portrait | Long-edge flip | Two PDF pages per sheet, book-style |
| **Booklet on A3** | A3 landscape | Short-edge flip | Two A4 pages per side, imposed so the stack folds in half (fold on the A4 long edge) into an A4 booklet |

## Ways to launch

1. **File Explorer right-click** on a `.pdf` → *PDF Print* → choose mode (prints immediately) or *Open PDF Print…* (opens the window).
2. **Window**: pick a file with *Browse…* or **drag and drop** one or more PDFs onto it.
3. **Edge** (later phase): see [docs/roadmap.md](docs/roadmap.md).
4. **Command line**: `PdfPrint.exe --mode booklet "C:\path\file.pdf"`.

## Status

**v0.1**: all three modes, right-click menu, window with browse and drag and drop, command line. Still waiting on the first real test prints on the OKI (see [docs/roadmap.md](docs/roadmap.md)).

## Install (current user, no admin)

```powershell
powershell -ExecutionPolicy Bypass -File scripts\install.ps1     # build, install, register right-click menu
powershell -ExecutionPolicy Bypass -File scripts\uninstall.ps1   # remove everything
```

This installs to `%LOCALAPPDATA%\Programs\PdfPrint`, adds a Start menu shortcut, and registers a signed sparse package, so **PDF Print** appears on the main Windows 11 right-click menu. The first install creates a self-signed certificate and asks once for admin (UAC) to trust it. Building the menu handler needs the MSVC C++ build tools and the Windows SDK. Without them, or with `-Classic`, the classic menu under *Show more options* is used instead.

In the window, the layout buttons only *select*; nothing prints until you press **Print**, which shows a summary of what will happen. Right-click menu items still print straight away.

## First test prints

Use the numbered PDFs in [samples/](samples/). Each page shows its number, a "TOP" arrow and its orientation, so mistakes are obvious:

1. `booklet-test-8-pages.pdf` → **Booklet (A3)**. Fold the 2 sheets; pages should read 1–8 in order, all upright.
2. `booklet-test-5-pages.pdf` → **Booklet (A3)**. Pages 6–8 should be blank at the back.
3. `mixed-orientation-4-pages.pdf` → **Double-sided A4**. Backs upright; landscape pages turned to fit.

If booklet backs come out upside down, set `"BookletFlipBackSides": true` in `%APPDATA%\PdfPrint\settings.json` (see [docs/printer-oki-c811.md](docs/printer-oki-c811.md)).

## Settings

`%APPDATA%\PdfPrint\settings.json` (created on first print from the window):

| Key | Default | Meaning |
|-----|---------|---------|
| `LastPrinter` | first OKI C811, else Windows default | Printer used by right-click printing |
| `RenderMethod` | `Vector` | `Bitmap` renders pages to images first (fallback for awkward drivers) |
| `BitmapDpi` | `600` | Resolution for `Bitmap` |
| `BookletFlipBackSides` | `false` | Turn booklet backs 180° |
| `PaperSource` | `{}` | Tray per mode, e.g. `{ "BookletA3": "Tray 2" }` |

Logs: `%LOCALAPPDATA%\PdfPrint\logs`.

## Documentation

- [CLAUDE.md](CLAUDE.md): guidance for AI-assisted development in this repo
- [docs/requirements.md](docs/requirements.md): what the app must do
- [docs/architecture.md](docs/architecture.md): tech stack, project layout, key design decisions
- [docs/booklet-imposition.md](docs/booklet-imposition.md): page-ordering maths for booklet mode
- [docs/shell-integration.md](docs/shell-integration.md): Explorer context menu, Edge, drag and drop
- [docs/printer-oki-c811.md](docs/printer-oki-c811.md): printer capabilities and duplex gotchas
- [docs/roadmap.md](docs/roadmap.md): phased delivery plan

## Prerequisites (development)

- Windows 10/11 x64
- .NET 10 SDK: `winget install Microsoft.DotNet.SDK.10`
- Visual Studio 2022+ / VS Code with C# Dev Kit (optional)

## Build

```powershell
dotnet build
dotnet test        # includes end-to-end tests via "Microsoft Print to PDF"; never touches a real printer
dotnet run --project src/PdfPrint.App -- "C:\path\to\file.pdf"
```
