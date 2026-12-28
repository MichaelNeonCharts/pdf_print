# Requirements

## Goal

Print a PDF correctly in one of four layouts with one or two clicks, with no fiddling in printer driver dialogs, and read it on screen first if needed.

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
| M4 | Booklet on A4 | As M3, on A4 landscape: folds to an A5 booklet. |

Common to all modes:

- **R1** Pages are scaled to fit the target area, aspect ratio preserved, centred. Never crop. (Option to disable scaling for pages that are already exactly A4: *actual size*. In M4 it only applies to pages that fit half a sheet, because larger ones would overlap.)
- **R2** Landscape source pages are auto-rotated to fit portrait A4 slots.
- **R3** Colour by default; option for greyscale.
- **R4** Copies (default 1). For duplex and booklet, copies are collated.
- **R5** Optional page range (e.g. `1-4, 7`). In booklet mode the range is applied *before* imposition.
- **R6** Printer selection defaults to the first installed printer whose name contains `OKI C811`, otherwise the Windows default. The last-used printer is remembered.
- **R7** The selected printer is asked, through Windows, whether it has A4, A3 and duplex, again each time another printer is selected. Layouts it can't do are greyed out with a short reason, and right-click printing refuses and explains why. If the driver doesn't answer within 10 seconds or doesn't say, the layout is allowed with a note. Printers that save a file (Microsoft Print to PDF) need no duplex.
- **R8** If the user's usual layout isn't available on the selected printer, select the nearest simpler one and say so: A3 booklet → A4 booklet → double-sided → single-sided. The usual layout is remembered and comes back with a printer that can do it.
- **R9** A job of more than 4 sheets of paper needs a second confirmation that states the number of sheets. The count covers all PDFs and copies, and every way of starting a print. Files selected together in Explorer count as one job.

### Viewing

A deliberately short list, agreed on 2026-12-27.

| ID | Feature | Behaviour |
|----|---------|-----------|
| V1 | Open | *View*, or a double-click in the file list, opens the PDF in its own window. |
| V2 | Move around | Scroll, Page Down/Up, Home/End, or type a page number. |
| V3 | Zoom | In, out and fit to width. |
| V4 | Print | Takes you back to the print window with that PDF selected. Printing itself is unchanged. |
| V5 | Print-blocked PDFs | Can always be viewed. They print only once the owner password has been typed. The password is never saved or logged, and there is no other way past the block. |
| V6 | Column reading | One column fills the window. Page Down goes down it, then to the next column, then to the next page; Page Up is the exact reverse. Anything that spans the page, and pages without columns, are shown at full width. Empty columns and the blank sides of scanned books are skipped. The number of columns (1-3) can be chosen by hand. |
| V7 | Vertical Japanese (beta) | Starts with whole lines fitted to the window's height; Page Down moves right to left, then to the next block or page. Zoomed in further, it goes down each line first. Can be switched off. |

Left out on purpose: search, copying text, notes, editing, form filling, PDFs that need a password to open, large-text view and read aloud, and becoming the default PDF app.

### Android viewer (PDF View)

A separate, view-only app, agreed on 2026-12-28.

| ID | Feature | Behaviour |
|----|---------|-----------|
| A1 | Open | With Android's own file chooser, or by choosing PDF View when a PDF is tapped in another app. |
| A2 | Move and zoom | Swipe, pinch, or tap the page number to jump to a page. |
| A3 | Column reading | As V6. A tap goes on; a tap in the top third of the page goes back. |
| A4 | Vertical Japanese (beta) | As V7. Pinch for larger text. |
| A5 | Print-blocked PDFs | Open for reading. |
| A6 | Volume buttons | While a PDF is open, volume down goes on and volume up goes back: by column or vertical step when that's on, otherwise by screen or page. Can be switched off, and the choice is remembered. |
| A7 | Turn button | Turns the page sideways, for wide text, and keeps it there even with Android's auto-rotate off. Another press turns it back. The place on the page is kept, and the bar is slimmer sideways. It never turns by itself for wide pages. Until the button is used, the app follows auto-rotate. |

Left out on purpose: printing, search, notes and PDFs that need a password to open. The app asks for no Android permissions.

### Launch methods

| ID | Method | Phase |
|----|--------|-------|
| L1 | Explorer right-click on `.pdf` → cascading *PDF View/Print* submenu: *View*, *Single-sided A4*, *Double-sided A4*, *Booklet (A3)*, *Booklet (A4)*, *Open PDF View/Print…* | 1 |
| L2 | Main window: *Browse…* file picker | 1 |
| L3 | Main window: drag and drop one or more PDFs | 1 |
| L4 | Command line (see below) | 1 |
| L5 | Multiple files selected in Explorer are queued in one instance | 1 |
| L6 | Launch from Edge | 3 |

Command line:

```
PdfPrint.exe [files...]                          open window with files loaded
PdfPrint.exe --view files...                     show each file in the viewer
PdfPrint.exe --mode single|duplex|booklet|booklet-a4   print directly, show progress toast/window only
             [--printer "<name>"] [--copies N]
             [--pages "1-4,7"] [--grey] files...
PdfPrint.exe --register | --unregister           add/remove Explorer integration (HKCU)
```

### UI (main window)

- Shows the file name, page count and a thumbnail of page 1 (later: a booklet sheet preview).
- The printer list, with the Windows default marked.
- Four large layout buttons that only **select** a mode (the last-used one is pre-selected), each showing its sheet count.
- A separate **Print** button with a summary (file → mode on printer, sheets, copies, options). Nothing prints until it's pressed, and it is briefly disabled afterwards to stop double prints.
- **Help** (or F1) opens the instructions, one HTML page that ships with the app and needs no internet.
- Collapsible *More options*: copies, page range, greyscale, actual size.
- Status line showing progress (`Sending sheet 3 of 6…`) and errors in plain English.

## Non-functional requirements

- **N1** No admin rights needed to install or register.
- **N2** Starts in under 1 second; a 20-page document reaches the spooler in under 10 seconds.
- **N3** Print quality: text must stay sharp (vector, or at least 600 dpi raster).
- **N4** Handles encrypted PDFs that allow printing. Shows a clear message when printing is not permitted or the PDF is password-protected.
- **N5** Settings stored in `%APPDATA%\PdfPrint\settings.json`; logs in `%LOCALAPPDATA%\PdfPrint\logs`.
- **N6** Distributed as a self-contained build in one setup file: current user only, no admin rights, no certificate, upgrades in place, uninstalls from Windows Settings, and carries the licence and third-party notices.

## Out of scope (for now)

- Printing non-PDF files.
- Viewer features beyond V1-V7.
- Any way round a print block without the owner password.
- N-up other than the booklet mode, posters, saddle-stitch creep compensation (may revisit).
- macOS, Linux and iOS.
- Android features beyond A1-A7.

## Manual test plan (real printer)

Use the PDFs in `samples/` (each page shows its number, a TOP arrow and its orientation).

1. M1 with a 3-page PDF: 3 sheets, correct order.
2. M2 with a 5-page PDF: 3 sheets, page 2 backs page 1 the right way up.
3. M3 with an 8-page PDF: 2 A3 sheets; fold → pages read 1–8 in order, all upright.
4. M3 with a 5-page PDF: pages 6–8 blank at the back of the booklet.
5. M3 with a landscape-page PDF: pages rotated and fit.
6. Right-click with 3 files selected: one window, 3 jobs queued.
7. M4 with the 8-page PDF: 2 A4 sheets; fold → an A5 booklet, pages 1–8 in order, all upright.
8. `print-blocked-owner-password-is-owner-test.pdf`: opens with *View*; *Print* stays off until the owner password `owner-test` is typed.
