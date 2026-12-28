# CLAUDE.md

Guidance for Claude Code (and other contributors) working in this repository.

## Project in one paragraph

PDF View/Print is a Windows desktop app (C# / .NET 10 / WPF) that shows PDFs and prints them in one of four modes: single-sided A4, double-sided A4, an A4 booklet imposed onto A3 sheets, or an A5 booklet imposed onto A4 sheets. The target printer is an OKI C811dn (installed locally as `OKI C811(PCL)`), but nothing may be hard-wired to that model: capabilities are read from the driver. It is launched from the Explorer right-click menu, from its own window (file picker, drag and drop), from the command line and, later, from Edge.

## Read first

- [docs/requirements.md](docs/requirements.md): scope; don't add features outside it without asking
- [docs/architecture.md](docs/architecture.md): stack, layering, and decisions already made
- [docs/booklet-imposition.md](docs/booklet-imposition.md): before touching booklet code

## Commands

```powershell
dotnet build                                   # build solution
dotnet test                                    # run all tests (incl. Microsoft Print to PDF integration)
dotnet test --filter "Category!=Integration"   # unit tests only
dotnet run --project src/PdfPrint.App -- <args>
powershell -ExecutionPolicy Bypass -File scripts\install.ps1   # publish + install + register (HKCU)
powershell -ExecutionPolicy Bypass -File scripts\build-setup.ps1   # setup file for other people (needs Inno Setup 6)
```

The Android viewer isn't in the solution:

```
dotnet test tests/PdfPrint.Android.Tests       # its logic, on any computer
dotnet build src/PdfPrint.Android -c Release   # needs `dotnet workload install android`
```

The installed copy in `%LOCALAPPDATA%\Programs\PdfPrint` must be closed before reinstalling. The repo has its own `nuget.config` because the machine's global NuGet config has no sources.

## Conventions

- **Layering**: `PdfPrint.Core` has no UI or WPF references. All imposition, page-order and print-settings logic lives there and is unit tested. `PdfPrint.App` is a thin shell.
- **Shared with Android**: `Core/Reading` and `Core/Pdf` are also compiled into `PdfPrint.Android`. Keep Windows-only APIs, and references to the rest of Core, out of them.
- **Pure functions for imposition**: page-order calculation takes a page count and returns sheet/side/slot assignments. No I/O, so it's easy to test.
- **Print blocks**: never add a way to print a print-blocked PDF without its owner password, and never save or log that password.
- **Licensing**: only permissive dependencies (MIT, BSD, Apache-2.0). Do **not** add AGPL/GPL libraries (e.g. iText, MuPDF, Ghostscript) or commercial-licensed ones. The app is MIT-licensed. When a shipped package is added or updated, copy its notices into `THIRD-PARTY-NOTICES.txt` from the package itself.
- **Names**: people see "PDF View/Print", or "PDF View and Print" in file and shortcut names, which can't have a slash. Everything internal stays `PdfPrint` (program, install folder, settings, registry keys, package, repository), so that new versions replace old ones.
- **No admin rights**: shell registration writes only to `HKCU`. Never require elevation.
- **Never print to a real printer during automated tests.** Tests print to `Microsoft Print to PDF` with `PrintRequest.OutputFile` set, then check pages by grey level. Real-printer checks are manual (see the test plan in requirements and `samples/`).
- **App tests use made-up printers** (`UiThread.Reset`). Anything new that prints, asks a printer or saves settings goes through the `App` hooks it replaces.
- **The setup file never touches certificates** and never needs admin. The signed Windows 11 menu package belongs to `install.ps1` only.
- **PDFium is not thread-safe**: every native call goes through `PdfDocument`, which locks `PdfiumNative.Sync`.
- **Don't change page settings per page** in `SheetPrintDocument`; many drivers restart duplex pairing when the DEVMODE changes mid-job.
- **Spelling**: UK English in UI text and docs (colour, organise).
- Nullable reference types on; warnings as errors in `Core`.

## Gotchas

- `System.Drawing.Printing.Duplex.Vertical` = **long-edge** flip; `Duplex.Horizontal` = **short-edge** flip. Both booklets (landscape sheets) need short-edge. See [docs/printer-oki-c811.md](docs/printer-oki-c811.md).
- Windows 11 shows classic registry context-menu verbs under *Show more options*. That is accepted for phase 1.
- Explorer launches one process per selected file. The app must be single-instance and forward extra files to the running instance.

## Git

- Default branch `main`. Repo is private on GitHub (`pdf_print`).
- Small, focused commits; keep docs updated in the same commit as behaviour changes.
