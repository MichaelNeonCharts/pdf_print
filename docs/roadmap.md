# Roadmap

## Phase 0: Setup

- [x] Private GitHub repo `pdf_print`
- [x] Planning docs
- [x] .NET 10 SDK
- [x] Solution skeleton (`PdfPrint.slnx`, Core, App, Core.Tests), `Directory.Build.props`, repo `nuget.config`
- [x] GitHub Actions: build and test on `windows-latest`

## Phase 1: MVP (v0.1)

Spikes:
- [x] **S1** PDFium to the printer: vector HDC rendering works and is the default; bitmap fallback kept (see architecture.md)
- [ ] **S2** Confirm OKI duplex orientation for A4 long-edge and A3 short-edge (**manual test print needed**)

Core:
- [x] `PrintMode`, `PrinterCapabilities`, `PrintSettingsFactory`
- [x] `BookletImposer` (pure ordering) plus unit tests
- [x] Render-time imposition (fit/rotate/centre, blanks, hard margins)
- [x] Page-range parser
- [x] Settings load/save, file log

App:
- [x] CLI (`--mode`, `--printer`, `--copies`, `--pages`, `--grey`, `--actual-size`, `--register`, `--unregister`)
- [x] Single instance plus named-pipe forwarding
- [x] Main window: file list, thumbnail, mode buttons with sheet counts, more options, job list
- [x] Browse and drag and drop
- [x] Direct-print pop-up for right-click
- [x] `--register`/`--unregister`: cascading context menu plus *Open with* entry
- [x] `scripts/install.ps1` → `%LOCALAPPDATA%\Programs\PdfPrint`

Exit criteria: all six manual tests in [requirements.md](requirements.md) pass on the OKI.

## Phase 2: Polish

- [ ] Booklet sheet preview in the window
- [ ] *Save booklet PDF…* (print to Microsoft Print to PDF with a chosen file name)
- [x] App icon
- [x] Confirm step in the window: layout buttons select, a separate **Print** button prints (with summary and a short double-click guard)
- [ ] Trim install size (139 MB self-contained; consider framework-dependent or trimming)
- [ ] Per-mode tray selection in the UI (exists in settings.json already)
- [x] Windows 11 top-level context menu (IExplorerCommand plus sparse package)
- [x] Shown as "PDF View/Print", with *View* first in the right-click menu
- [x] One page of instructions, behind **Help** and in the Start menu
- [x] Setup file (Inno Setup, not signed)
- [ ] Sign the setup file, and then offer the Windows 11 menu in it
- [ ] Send To shortcuts

## Phase 2b: Viewer

- [x] Viewer window: open, scroll, page number, zoom, back to print
- [x] View print-blocked PDFs; print them with the owner password only
- [x] Column reading with Page Down
- [x] Vertical Japanese with Page Down (beta)
- [ ] Try column and vertical reading on real documents and tune the limits in `ColumnFinder` and `VerticalTextFinder`

## Phase 2c: Printing

- [x] Second confirmation above 4 sheets, for every way of printing
- [x] A4 booklet (folds to A5)
- [x] Grey out layouts the selected printer can't do
- [ ] Check the A4 booklet and the printer check on the OKI (**manual test print needed**)

## Phase 2d: Android viewer (v0.1)

- [x] Open, swipe, pinch, go to page
- [x] Column reading and vertical Japanese (beta), by tap or volume button
- [x] Tested on emulators (Android 7.0 and a current version)
- [ ] Try it on a real phone
- [ ] Decide how to share it, and make a signing key for that

## Phase 3: Edge

- [ ] Evaluate an Edge extension with a native-messaging host (see [shell-integration.md](shell-integration.md) option C)

## Ideas / maybe

- Creep compensation and signatures for long booklets
- Print-cost estimate (sheets, clicks)
