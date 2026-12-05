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

Planning: documentation only, no code yet. See [docs/roadmap.md](docs/roadmap.md).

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

## Build (once code exists)

```powershell
dotnet build
dotnet test
dotnet run --project src/PdfPrint.App -- "C:\path\to\file.pdf"
```
