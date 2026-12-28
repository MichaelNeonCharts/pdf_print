# PDF View/Print

A small Windows desktop application for viewing PDFs and printing them in one of four fixed layouts, tuned for the **OKI C811dn** (and similar A3 duplex colour lasers).

| Mode | Paper | Duplex | Result |
|------|-------|--------|--------|
| **Single-sided A4** | A4 portrait | Off | One PDF page per sheet |
| **Double-sided A4** | A4 portrait | Long-edge flip | Two PDF pages per sheet, book-style |
| **Booklet on A3** | A3 landscape | Short-edge flip | Two A4 pages per side, imposed so the stack folds in half (fold on the A4 long edge) into an A4 booklet |
| **Booklet on A4** | A4 landscape | Short-edge flip | The same on A4 paper: pages shrink to half size and the stack folds into an A5 booklet |

## Ways to launch

1. **File Explorer right-click** on a `.pdf` → *PDF View/Print* → *View* (opens it in the viewer), a layout (prints immediately) or *Open PDF View/Print…* (opens the window).
2. **Window**: pick a file with *Browse…* or **drag and drop** one or more PDFs onto it.
3. **Edge** (later phase): see [docs/roadmap.md](docs/roadmap.md).
4. **Command line**: `PdfPrint.exe --mode booklet "C:\path\file.pdf"` (`booklet-a4` for the A4 booklet).

For everyday use there's a one-page guide: [docs/instructions.md](docs/instructions.md). It's installed with the app, under **Help** and in the Start menu.

## Viewing

Select a PDF in the window and press **View**, or double-click it. It opens in its own window:

- **Move around**: scroll, use Page Down and Page Up, or type a page number and press Enter.
- **Zoom**: − and + (or Ctrl with − or +, or Ctrl and the mouse wheel), and **Fit width** (Ctrl+0).
- **Columns**: one column fills the window. Page Down goes down it, then to the next column, then to the next page; Page Up goes back the same way. Titles and pictures across the page are shown at full width, and so are pages where no columns are found. An empty column is skipped, and so is a blank side of a scanned book. If the wrong columns are found, choose 1, 2 or 3 yourself.
- **Vertical Japanese (beta)**: whole lines fit the window's height, and Page Down moves from right to left, then to the next page. Zoom in further and Page Down goes down each line before moving left to the next one. Tilted scans and lines beside pictures can be miscounted; press the button again to switch it off.
- **Print…** goes back to the print window with that PDF selected.

**Print-blocked PDFs** can be viewed. To print one, select it and press **Enter owner password…**. The password is only kept in memory while the PDF is in the list. Without it the block stays; there is no way round it, and right-click printing always refuses.

## Android viewer

**PDF View** is a view-only companion for Android 7 or later, in [src/PdfPrint.Android](src/PdfPrint.Android). It uses the same column and vertical Japanese reading.

- **Open** a PDF from the app, or tap one in your files and choose *PDF View*.
- **Move and zoom** by swiping and pinching. Tap the page number to jump to a page.
- **Columns** and **Vertical (beta)**: tap the page to go on, or its top third to go back.
- **Volume buttons** do the same: down goes on, up goes back. *More* has a switch to turn this off.
- **Turn** the page sideways for wide text with the button beside the page number, even with auto-rotate off. Press it again to turn back.

It doesn't print, search or open password-protected PDFs, and it asks for no permissions. It's a test version: build it with `dotnet workload install android` and `dotnet build src/PdfPrint.Android -c Release`.

## Status

**v0.2**: viewer, all four modes, right-click menu, setup file, window with browse and drag and drop, command line. Still waiting on the first real test prints on the OKI (see [docs/roadmap.md](docs/roadmap.md)).

## Install with the setup file

`PdfViewPrint-Setup-<version>.exe` installs for the current user. It needs no admin rights and no developer tools, and Windows Settings can uninstall it. It also replaces a copy installed by the script below.

- **Right-click menu:** it's under *Show more options*. The setup file isn't signed, and it never adds a certificate to the PC, so it can't use the main Windows 11 menu.
- **Windows warning:** because it isn't signed, Windows may say *Windows protected your PC*. Choose *More info*, then *Run anyway*. PCs with Smart App Control switched on may refuse it altogether.
- **Settings and logs** stay after uninstalling, in `%APPDATA%\PdfPrint` and `%LOCALAPPDATA%\PdfPrint`.

To build it, install [Inno Setup 6](https://jrsoftware.org/isdl.php) and run `scripts\build-setup.ps1`; the file goes to `artifacts\`. The GitHub checks build it too, then install, start, upgrade and remove it on a clean Windows machine. It's kept for 7 days on the page of each run, under *Artifacts*.

## Install from the source (developers)

```powershell
powershell -ExecutionPolicy Bypass -File scripts\install.ps1     # build, install, register right-click menu
powershell -ExecutionPolicy Bypass -File scripts\uninstall.ps1   # remove everything
```

This installs to `%LOCALAPPDATA%\Programs\PdfPrint`, adds a Start menu shortcut (*PDF View and Print*), and registers a signed sparse package, so **PDF View/Print** appears on the main Windows 11 right-click menu. The first install creates a self-signed certificate and asks once for admin (UAC) to trust it. Building the menu handler needs the MSVC C++ build tools and the Windows SDK. Without them, or with `-Classic`, the classic menu under *Show more options* is used instead.

In the window, the layout buttons only *select*; nothing prints until you press **Print**, which shows a summary of what will happen. Right-click menu items print straight away, unless the job is a big one.

**More than 4 sheets of paper** (8 sides double-sided) are never printed without a second question. The count covers every PDF and every copy in the job. It applies to the window, the right-click menu and the command line, and *No* is the default answer.

**Printer check.** Windows is asked whether the selected printer takes A3 and A4 paper and prints double-sided. Layouts it can't do are greyed out with the reason; hold the mouse over one for the details. Nothing is blocked when the driver doesn't say. If your usual layout isn't available, the nearest simpler one is selected (A3 booklet, A4 booklet, double-sided, single-sided) with a note, and your usual one comes back when you change printer again.

## First test prints

Use the numbered PDFs in [samples/](samples/). Each page shows its number, a "TOP" arrow and its orientation, so mistakes are obvious:

1. `booklet-test-8-pages.pdf` → **Booklet (A3)**. Fold the 2 sheets; pages should read 1–8 in order, all upright.
2. `booklet-test-5-pages.pdf` → **Booklet (A3)**. Pages 6–8 should be blank at the back.
3. `booklet-test-8-pages.pdf` → **Booklet (A4)**. The same check on 2 A4 sheets, folding to A5.
4. `mixed-orientation-4-pages.pdf` → **Double-sided A4**. Backs upright; landscape pages turned to fit.

For the viewer: `reading-columns-3-pages.pdf`, `reading-book-scan-8-pages.pdf`, `reading-vertical-japanese-3-pages.pdf` and `print-blocked-owner-password-is-owner-test.pdf` (the owner password is `owner-test`).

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
- [docs/instructions.md](docs/instructions.md): the guide for users. After changing it, run `python scripts/make-instructions.py`, which makes the HTML page that ships with the app
- [docs/shell-integration.md](docs/shell-integration.md): Explorer context menu, Edge, drag and drop
- [docs/printer-oki-c811.md](docs/printer-oki-c811.md): printer capabilities and duplex gotchas
- [docs/roadmap.md](docs/roadmap.md): phased delivery plan

## Copyright and licence

Copyright (c) 2026 Michael Reeves. Released under the [MIT License](LICENSE).

The installed app includes PDFium and the .NET runtime, which have their own licences. They are listed in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt), which is installed next to the app.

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
