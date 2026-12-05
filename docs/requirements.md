# Requirements

## Goal

Print a PDF correctly in one of three layouts with one or two clicks, with no fiddling in printer driver dialogs.

## Users and environment

- Single user, Windows 11 Pro, home/office network.
- Primary printer: OKI C811dn (A3 colour LED, auto-duplex, installed as `OKI C811(PCL)`).
- Must also work on any similar printer whose driver reports A3, A4 and duplex support.

## Functional requirements

### Print modes

| ID | Mode | Behaviour |
|----|------|-----------|
| M1 | Single-sided A4 | Each PDF page on its own A4 portrait sheet, simplex. |
| M2 | Double-sided A4 | A4 portrait, duplex with long-edge flip. Odd pages on fronts. |
| M3 | Booklet on A3 | Pages imposed two-up on A3 landscape, duplex with short-edge flip. Folding the stack in half gives an A4 booklet with the fold on the A4 long edge. Page count padded with blanks to a multiple of 4. See [booklet-imposition.md](booklet-imposition.md). |

Common to all modes:

- **R1** Pages are scaled to fit the target area, aspect ratio preserved, centred. Never crop. (Option to disable scaling for pages that are already exactly A4: *actual size*.)
- **R2** Landscape source pages are auto-rotated to fit portrait A4 slots.
- **R3** Colour by default; option for greyscale.
- **R4** Copies (default 1). For duplex and booklet, copies are collated.
- **R5** Optional page range (e.g. `1-4, 7`). In booklet mode the range is applied *before* imposition.
- **R6** Printer selection defaults to the first installed printer whose name contains `OKI C811`, otherwise the Windows default. The last-used printer is remembered.
- **R7** Before printing, warn if the selected printer reports no duplex (M2, M3) or no A3 (M3). In the window the user can choose to print anyway; right-click printing refuses and explains why.

### Launch methods

| ID | Method | Phase |
|----|--------|-------|
| L1 | Explorer right-click on `.pdf` → cascading *PDF Print* submenu: *Single-sided A4*, *Double-sided A4*, *Booklet (A3)*, *Open PDF Print…* | 1 |
| L2 | Main window: *Browse…* file picker | 1 |
| L3 | Main window: drag and drop one or more PDFs | 1 |
| L4 | Command line (see below) | 1 |
| L5 | Multiple files selected in Explorer are queued in one instance | 1 |
| L6 | Launch from Edge | 3 |

Command line:

```
PdfPrint.exe [files...]                          open window with files loaded
PdfPrint.exe --mode single|duplex|booklet        print directly, show progress toast/window only
             [--printer "<name>"] [--copies N]
             [--pages "1-4,7"] [--grey] files...
PdfPrint.exe --register | --unregister           add/remove Explorer integration (HKCU)
```

### UI (main window)

- Shows the file name, page count and a thumbnail of page 1 (later: a booklet sheet preview).
- Three large layout buttons that only **select** a mode (the last-used one is pre-selected), each showing its sheet count.
- A separate **Print** button with a summary (file → mode on printer, sheets, copies, options). Nothing prints until it's pressed, and it is briefly disabled afterwards to stop double prints.
- Collapsible *More options*: printer, copies, page range, greyscale, actual size.
- Status line showing progress (`Sending sheet 3 of 6…`) and errors in plain English.

## Non-functional requirements

- **N1** No admin rights needed to install or register.
- **N2** Starts in under 1 second; a 20-page document reaches the spooler in under 10 seconds.
- **N3** Print quality: text must stay sharp (vector, or at least 600 dpi raster).
- **N4** Handles encrypted PDFs that allow printing. Shows a clear message when printing is not permitted or the PDF is password-protected.
- **N5** Settings stored in `%APPDATA%\PdfPrint\settings.json`; logs in `%LOCALAPPDATA%\PdfPrint\logs`.
- **N6** Distributed as a self-contained single-folder build (later: MSIX or installer).

## Out of scope (for now)

- Printing non-PDF files.
- N-up other than the booklet mode, posters, saddle-stitch creep compensation (may revisit).
- macOS/Linux.

## Manual test plan (real printer)

Use the PDFs in `samples/` (each page shows its number, a TOP arrow and its orientation).

1. M1 with a 3-page PDF: 3 sheets, correct order.
2. M2 with a 5-page PDF: 3 sheets, page 2 backs page 1 the right way up.
3. M3 with an 8-page PDF: 2 A3 sheets; fold → pages read 1–8 in order, all upright.
4. M3 with a 5-page PDF: pages 6–8 blank at the back of the booklet.
5. M3 with a landscape-page PDF: pages rotated and fit.
6. Right-click with 3 files selected: one window, 3 jobs queued.
