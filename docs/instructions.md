# PDF View/Print: instructions

PDF View/Print shows PDFs on screen and prints them in four layouts: single-sided, double-sided, and two kinds of booklet.

## Install it

1. Double-click **PdfViewPrint-Setup**. You don't need admin rights.
2. Windows may say *Windows protected your PC*, because the file isn't signed. If you got it from someone you trust, choose **More info**, then **Run anyway**.
3. Follow the steps. The program is then in the Start menu as **PDF View and Print**.

A newer version installs over the old one. Your settings are kept.

## Add and view PDFs

1. Open **PDF View and Print** from the Start menu.
2. Drag your PDFs onto the window, or choose **Browse…**
3. To read one on screen, select it and choose **View**, or double-click it.

You can also right-click a PDF in File Explorer and choose **Show more options**, then **PDF View/Print**. **View** shows the PDF, the layouts print it straight away, and **Open PDF View/Print…** opens the window.

## Print

![The print window, with the printer, the four layouts and the Print button](images/instructions-print.png)

1. Choose your printer.
2. Choose a layout.
3. Check the summary, then choose **Print**. It prints every PDF in the list.

- **Single-sided A4:** one page on each sheet.
- **Double-sided A4:** pages on both sides, turned like a book.
- **Booklet (A3):** A3 sheets that fold into an A4 booklet.
- **Booklet (A4):** A4 sheets that fold into an A5 booklet, so the text is smaller.

Copies, page numbers, greyscale and actual size are under **More options**.

**Folding a booklet:** keep the sheets in the order they came out. Turn the stack so that page 1 faces you on the right-hand half, then fold the left-hand half back behind it. Page 1 is the front cover. Any blank pages are at the back.

**More than 4 sheets of paper:** PDF View/Print asks again before it prints. The count includes every PDF and every copy.

**A greyed-out layout:** the printer can't do it, for example because it has no A3 paper. Hold the mouse over the layout to see why. If your printer does print double-sided, check that its duplex unit is switched on in the printer's properties in Windows.

## Read in columns

![The viewer with one column filling the window](images/instructions-columns.png)

1. In the viewer, choose **Columns**. One column fills the window.
2. Press **Page Down** to go down the column, then to the next column, then to the next page. **Page Up** goes back.

If the wrong columns are found, choose 1, 2 or 3 columns in the list beside the button.

**Vertical Japanese (beta):** choose this button for text that runs from top to bottom. Page Down then moves from right to left. Zoom in further, and it goes down each line first. It can miscount lines on tilted scans.

To zoom, use **−** and **+**, or hold Ctrl and turn the mouse wheel.

## PDFs that can't be printed

Some authors block printing. You can still view these PDFs. To print one, select it, choose **Enter owner password…** and type the password its author set. PDF View/Print doesn't save the password, and it can't print the PDF without it.

PDFs that need a password just to open can't be used here.

## If the backs of a booklet are upside down

Some printers turn the paper the other way. Close PDF View/Print, press the Windows key and R, type `%APPDATA%\PdfPrint\settings.json` and press Enter. Change `"BookletFlipBackSides": false` to `true`, save the file and print again.

## Uninstall it

Open Windows **Settings**, then **Apps**, then **Installed apps**. Find **PDF View/Print**, choose the three dots, then **Uninstall**.

Copyright (c) 2026 Michael Reeves. PDF View/Print is free to use under the MIT License.
