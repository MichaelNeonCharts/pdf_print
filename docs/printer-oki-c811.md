# Printer notes: OKI C811dn

## Installed on the development machine (queried 2026-12-05)

| Property | Value |
|----------|-------|
| Queue name | `OKI C811(PCL)` |
| Driver | OKI C811(PCL) |
| Port | `IP_OKI-C811dn` (network) |
| `CanDuplex` | True |
| Paper sizes (relevant) | A4 (`PaperKind.A4`, raw 9), A3 (`PaperKind.A3`, raw 8), Tabloid |
| Sources | Auto, Multipurpose Tray, Tray 1, Tray 2 |
| Defaults | A4, simplex, colour |

## Hardware capabilities (C811dn)

- A3 colour LED, automatic duplex up to A3 (and SRA3 via the MP tray).
- Paper weights up to 256 g/m² in the MP tray; duplex is typically limited to lighter stock (check the manual for the exact figure). Booklet covers on heavy card may need manual duplex.
- PCL and PostScript drivers are both available. We use whatever queue the user picks; the app relies only on standard GDI `DEVMODE` fields.

## Duplex mapping: the important gotcha

.NET `System.Drawing.Printing.Duplex` maps to `DEVMODE.dmDuplex`:

| .NET value | DEVMODE | Meaning | Use for |
|------------|---------|---------|---------|
| `Simplex` | `DMDUP_SIMPLEX` | one-sided | M1 single-sided A4 |
| `Vertical` | `DMDUP_VERTICAL` | flip on **long edge** | M2 A4 portrait duplex |
| `Horizontal` | `DMDUP_HORIZONTAL` | flip on **short edge** | M3 A3 and M4 A4 landscape booklets |

Some drivers interpret these relative to the **portrait** orientation even when `Landscape = true`. If the back of a booklet sheet comes out upside down on the OKI, the fix lives in **one place** (`PrintSettingsFactory`): swap to `Vertical` for landscape, or rotate back sides 180° in the imposed PDF. The setting `"BookletFlipBackSides": true` in `%APPDATA%\PdfPrint\settings.json` is the escape hatch: it turns the back sides of both booklets 180°. **Verify with tests 3 and 7 in the requirements manual test plan before release.**

## Paper selection

- Select `PaperSize` by `Kind` (`PaperKind.A3`/`A4`), falling back to `RawKind` 8/9, then to a name containing "A3"/"A4". Never assume an index.
- Paper source: default `Auto` (the printer picks the tray loaded with the matching size). Allow a per-mode override in settings, e.g. booklet → `Tray 2` if A3 is kept there.

## Other similar printers

Anything whose driver reports `CanDuplex` and an A3 `PaperSize` should work (e.g. OKI C824/C834/C844, other A3 office MFPs). Layouts that need something the driver doesn't report are greyed out (R7).

## What the driver is asked

- `DC_PAPERS`/`DC_PAPERNAMES` (through `PrinterSettings.PaperSizes`): is A3 or A4 in the list? An empty list means "didn't say".
- `DC_DUPLEX`: 1 yes, 0 no, −1 didn't say. `PrinterSettings.CanDuplex` turns −1 into "no", so `PrinterNative` asks again.
- The port: `PORTPROMPT:` or `FILE:` means the "printer" saves a file.
- Many drivers answer "no" to duplex until the duplex unit is ticked under *Printer properties → Device options*. Some A4 printers list A3 because they can shrink it; that can't be told apart.
