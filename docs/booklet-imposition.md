# Booklet imposition (A4 booklet on A3, A5 booklet on A4)

Everything below describes A3 sheets. The A4 booklet (`PrintMode.BookletA4`) uses the same page order, short-edge flip and code; only the paper differs: A4 landscape (297 × 210 mm) with two A5 slots (148.5 × 210 mm). A4 pages are scaled to about 70% to fit.

## Physical layout

- Sheet: **A3 landscape** (420 × 297 mm).
- Each side holds **two A4 portrait slots** (210 × 297 mm), left and right.
- The stack is folded down the vertical centre line. That line is the **long edge of each A4 page**, so the result is a normal portrait A4 booklet (saddle-stitched or just folded).
- Duplex must flip on the **short edge** of the A3 sheet so the back side is the right way up.

```
        A3 landscape: front of sheet 1 (8-page doc)
┌───────────────────┬───────────────────┐
│                   │                   │
│        8          │         1         │
│                   │                   │
└───────────────────┴───────────────────┘
                  fold
```

## Page ordering

Let `n` = source page count (after any page range is applied).

1. `N = ceil(n / 4) * 4` (pad with blanks; blanks go at the **end**, inside the back cover).
2. Sheets `S = N / 4`.
3. For sheet `s` = 0 … S−1 (1-based page numbers):

| Side | Left slot | Right slot |
|------|-----------|------------|
| Front | `N − 2s` | `2s + 1` |
| Back | `2s + 2` | `N − 2s − 1` |

Any page number > `n` is a blank.

The print job has `2S` printed sides in the order: sheet 0 front, sheet 0 back, sheet 1 front, …

### Worked examples

**n = 8** (N = 8, 2 sheets)

| Sheet | Front L/R | Back L/R |
|-------|-----------|----------|
| 1 | 8 / 1 | 2 / 7 |
| 2 | 6 / 3 | 4 / 5 |

**n = 5** (N = 8; pages 6, 7, 8 blank)

| Sheet | Front L/R | Back L/R |
|-------|-----------|----------|
| 1 | – / 1 | 2 / – |
| 2 | – / 3 | 4 / 5 |

**n = 1** (N = 4): front `– / 1`, back `– / –`. Warn the user that booklet mode is pointless here, but still allow it.

## Placement within a slot

- Each half of the A3 sheet is a slot, inset on every side by the printer's largest hard margin, so nothing is clipped. That leaves a small gap either side of the fold.
- Fit the source page into the slot preserving aspect ratio, then centre it.
- Landscape source page (width > height after applying `/Rotate`): turn 90° anticlockwise (top to the left) before fitting.
- PDFium supplies the page's **CropBox** size after `/Rotate`, i.e. what viewers show.
- Implemented in `PageLayout` (geometry) and `SheetPrintDocument` (rendering); there's no intermediate PDF.

## Tests (in `PdfPrint.Core.Tests`)

- Ordering for n = 1, 2, 3, 4, 5, 8, 9, 16, 17, 100: every source page appears exactly once, and blanks = N − n.
- For every sheet, front-left + front-right = N + 1 and back-left + back-right = N + 1 (counting blanks by their padded number).
- Turning a sheet on its short edge puts the back's left half behind the front's right half, so back-left = front-right + 1 and back-right = front-left − 1.
- Integration: printing a 5-page booklet to Microsoft Print to PDF gives `N / 2` = 4 pages of 1190.55 × 841.89 pt (841.89 × 595.28 pt on A4) with the expected page or blank in each half.

## Future (not in scope yet)

- **Creep** compensation for thick booklets (inner pages shifted towards the fold).
- **Signatures**: split very long documents into several nested booklets (e.g. 5 sheets each) for easier folding.
