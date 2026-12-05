# Roadmap

## Phase 0: Setup

- [x] Private GitHub repo `pdf_print`
- [x] Planning docs
- [ ] Install .NET 10 SDK
- [ ] Create solution skeleton (`PdfPrint.slnx`, Core, App, Core.Tests), `Directory.Build.props`, `.editorconfig`
- [ ] GitHub Actions: build and test on `windows-latest`

## Phase 1: MVP

Spikes first:
- [ ] **S1** Render PDF via PDFium to `PrintDocument` (bitmap at 600 dpi); measure quality and spool size; try direct HDC rendering
- [ ] **S2** Confirm OKI duplex orientation for A4 long-edge and A3 short-edge (manual test print)

Core:
- [ ] `PrintMode`, `PrinterCapabilities`, `PrintSettingsFactory`
- [ ] `BookletImposer` (pure ordering) plus full unit tests
- [ ] `ImposedDocumentBuilder` (PDFsharp, fit/rotate/centre, blanks)
- [ ] Page-range parser
- [ ] Settings load/save

App:
- [ ] CLI parsing (`--mode`, `--printer`, `--copies`, `--pages`, `--grey`, `--register`, `--unregister`)
- [ ] Single-instance plus named-pipe forwarding
- [ ] Main window: file info, three mode buttons, more options, status
- [ ] Browse and drag and drop
- [ ] Direct-print mode with a small progress window or toast
- [ ] `--register`/`--unregister`: cascading context menu plus *Open with* entry
- [ ] Self-contained publish to `%LOCALAPPDATA%\Programs\PdfPrint`

Exit criteria: all six manual tests in [requirements.md](requirements.md) pass on the OKI.

## Phase 2: Polish

- [ ] Booklet sheet preview in the window
- [ ] *Save booklet PDF…*
- [ ] Windows 11 top-level context menu (IExplorerCommand plus sparse package)
- [ ] Installer or MSIX
- [ ] Send To shortcuts

## Phase 3: Edge

- [ ] Evaluate an Edge extension with a native-messaging host (see [shell-integration.md](shell-integration.md) option C)

## Ideas / maybe

- Creep compensation and signatures for long booklets
- Per-mode tray selection in the UI
- Print-cost estimate (sheets, clicks)
