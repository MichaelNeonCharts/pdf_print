# Shell integration

How the app is launched from outside its own window.

## 1. Explorer right-click (phase 1)

Register per-user (no admin) under the `.pdf` system file association, so it works whichever app is the default PDF viewer:

```
HKCU\Software\Classes\SystemFileAssociations\.pdf\shell\PdfPrint
    MUIVerb        = "PDF View/Print"
    Icon           = "<install>\PdfPrint.exe,0"
    SubCommands    = ""                      ; makes it a cascading menu
    \shell\1view
        (Default)  = "View"
        \command   (Default) = "<install>\PdfPrint.exe" --view "%1"
    \shell\2single
        (Default)  = "Single-sided A4"
        \command   (Default) = "<install>\PdfPrint.exe" --mode single "%1"
    \shell\3duplex
        (Default)  = "Double-sided A4"
        \command   (Default) = "<install>\PdfPrint.exe" --mode duplex "%1"
    \shell\4booklet
        (Default)  = "Booklet (A3)"
        \command   (Default) = "<install>\PdfPrint.exe" --mode booklet "%1"
    \shell\5booklet-a4
        (Default)  = "Booklet (A4)"
        \command   (Default) = "<install>\PdfPrint.exe" --mode booklet-a4 "%1"
    \shell\6open
        (Default)  = "Open PDF View/Print…"
        CommandFlags = dword:0x20            ; separator before this item
        \command   (Default) = "<install>\PdfPrint.exe" "%1"
```

- Written by `PdfPrint.exe --register` and removed by `--unregister`. Call `SHChangeNotify(SHCNE_ASSOCCHANGED)` afterwards.
- **Multi-select:** Explorer starts one process per file (the limit is 15 files by default). The single-instance pipe merges them into one queue, and `DirectPrint` waits until no more arrive for a second, so that the whole selection is counted and asked about once (R9). So the user sees one window or one progress toast.
- **Windows 11:** these verbs appear under *Show more options* (or Shift+F10). The setup file always uses them, and `install.ps1` does with `-Classic` or if the package step fails.

### Windows 11 top-level menu (implemented)

- `src/PdfPrint.Shell/PdfPrintShell.cpp`: a native C++ `IExplorerCommand` (WRL, CLSID `434B4221-8757-4595-9FE3-0840FB4212AC`). It shows a *PDF View/Print* flyout with the same six items and launches `PdfPrint.exe` from its own folder with **all selected files in one process**. Built by `build.ps1` with `/utf-8`, which matters because the machine's code page is Japanese (without it "…" came out garbled).
- `src/PdfPrint.Shell/Package/AppxManifest.xml`: a sparse package (`AllowExternalContent`) declaring `windows.fileExplorerContextMenus` for `.pdf` plus the COM class. `scripts/install.ps1` fills in the version, packs it with `makeappx`, signs it with a self-signed `CN=PdfPrint Dev` certificate (kept in CurrentUser\My and trusted in LocalMachine\TrustedPeople after one UAC prompt), and registers it with `Add-AppxPackage -ExternalLocation <install dir>`.
- When the package is registered, `--register --no-classic-menu` skips the classic registry submenu to avoid a duplicate under *Show more options*. The *Open with* entry is still added.
- Explorer may keep the old DLL loaded during a reinstall; the installer renames it out of the way.
- Windows 11's flyout ignores `ECF_SEPARATORBEFORE`, so there's no separator before *Open PDF View/Print…* there.

### Optional: Send To

Drop `.lnk` shortcuts such as `PDF View and Print - Booklet.lnk` into `shell:sendto`. It's a trivial fallback that also works for multi-select. Could be added by `--register`.

## 2. Window: file picker and drag and drop (phase 1)

- *Browse…* uses `Microsoft.Win32.OpenFileDialog` with the `*.pdf` filter and multi-select.
- The window sets `AllowDrop=true` and accepts `DataFormats.FileDrop`; non-PDF files are rejected with a message.
- Dropping onto the **exe or a desktop shortcut** also works for free, because Windows passes the paths as arguments.

## 3. Microsoft Edge (phase 3)

Edge renders PDFs in its own viewer and its print dialog can't run our imposition. Options, simplest first:

| Option | How | Effort |
|--------|-----|--------|
| **A. Open externally** | Register PdfPrint as an *Open with* handler for `.pdf` (`HKCU\Software\Classes\Applications\PdfPrint.exe` + `OpenWithProgids`). In Edge turn on *Settings → Cookies and site permissions → PDF documents → Always download PDF files*, then open the download (or set PdfPrint as the `.pdf` handler / use *Open with*). PDFs then open in the PdfPrint window. | Low |
| **B. Download and right-click** | Use the Edge downloads flyout → *Show in folder* → right-click. No code needed. | None |
| **C. Edge extension + native messaging** | Toolbar button / context-menu item "Print with PDF View/Print" sends the current PDF URL to a native-messaging host (PdfPrint.exe), which downloads it and opens the window. Needs an extension manifest plus an HKCU native-messaging registration. | Medium |

Plan: ship **A** in phase 1 as part of `--register` (it's cheap) and evaluate **C** in phase 3.

## Uninstall

`--unregister` removes every key written above, plus any Send To shortcuts. Nothing is written outside HKCU, `%APPDATA%\PdfPrint` and `%LOCALAPPDATA%\PdfPrint`.
