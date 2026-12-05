# Booklet imposition (A4 booklet on A3)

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

The output PDF has `2S` pages in the order: sheet 0 front, sheet 0 back, sheet 1 front, …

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

- Fit the source page into 210 × 297 mm preserving aspect ratio, then centre it.
- Landscape source page (width > height after applying `/Rotate`): rotate 90° clockwise before fitting.
- Optional inner margin (gutter) setting, default 0 mm. Content is never cropped.
- Use the page's **CropBox** as the visible area (what viewers show), not the MediaBox.

## Unit tests that must exist

- Ordering for n = 1, 2, 3, 4, 5, 8, 9, 16, 17, 100: every source page appears exactly once, and blanks = N − n.
- For every sheet, front-left + front-right = N + 1 and back-left + back-right = N + 1 (counting blanks by their padded number).
- Output PDF has `N / 2` pages, all 420 × 297 pt-equivalent (1190.55 × 841.89 pt).

## Future (not in scope yet)

- **Creep** compensation for thick booklets (inner pages shifted towards the fold).
- **Signatures**: split very long documents into several nested booklets (e.g. 5 sheets each) for easier folding.
