using System.Runtime.InteropServices;

namespace PdfPrint.Core.Pdf;

/// <summary>
/// Minimal P/Invoke surface for PDFium (bblanchon.PDFium.Win32 binaries).
/// PDFium is not thread-safe: every call must hold <see cref="Sync"/>.
/// </summary>
internal static class PdfiumNative
{
    private const string Lib = "pdfium";

    public static readonly Lock Sync = new();

    public const int FPDF_ANNOT = 0x01;
    public const int FPDF_LCD_TEXT = 0x02;
    public const int FPDF_GRAYSCALE = 0x08;
    public const int FPDF_PRINTING = 0x800;

    public const uint FPDF_ERR_SUCCESS = 0;
    public const uint FPDF_ERR_UNKNOWN = 1;
    public const uint FPDF_ERR_FILE = 2;
    public const uint FPDF_ERR_FORMAT = 3;
    public const uint FPDF_ERR_PASSWORD = 4;
    public const uint FPDF_ERR_SECURITY = 5;

    /// <summary>Permission bit 3 (value 4): print the document.</summary>
    public const uint PERM_PRINT = 0x4;

    private static bool _initialised;

    public static void EnsureInitialised()
    {
        lock (Sync)
        {
            if (_initialised) return;
            FPDF_InitLibrary();
            _initialised = true;
        }
    }

    [DllImport(Lib)] public static extern void FPDF_InitLibrary();
    [DllImport(Lib)] public static extern uint FPDF_GetLastError();

    [DllImport(Lib)]
    public static extern IntPtr FPDF_LoadMemDocument64(IntPtr data, nuint size, [MarshalAs(UnmanagedType.LPUTF8Str)] string? password);

    [DllImport(Lib)] public static extern void FPDF_CloseDocument(IntPtr document);
    [DllImport(Lib)] public static extern int FPDF_GetPageCount(IntPtr document);
    [DllImport(Lib)] public static extern uint FPDF_GetDocPermissions(IntPtr document);

    [DllImport(Lib)] public static extern IntPtr FPDF_LoadPage(IntPtr document, int pageIndex);
    [DllImport(Lib)] public static extern void FPDF_ClosePage(IntPtr page);
    [DllImport(Lib)] public static extern float FPDF_GetPageWidthF(IntPtr page);
    [DllImport(Lib)] public static extern float FPDF_GetPageHeightF(IntPtr page);

    /// <summary>Quarter turns that the page's /Rotate asks for (0-3).</summary>
    [DllImport(Lib)] public static extern int FPDFPage_GetRotation(IntPtr page);

    [DllImport(Lib)] public static extern IntPtr FPDFText_LoadPage(IntPtr page);
    [DllImport(Lib)] public static extern void FPDFText_ClosePage(IntPtr textPage);
    [DllImport(Lib)] public static extern int FPDFText_CountChars(IntPtr textPage);

    /// <summary>A character's box in points, measured from the bottom left of the page.</summary>
    [DllImport(Lib)]
    public static extern int FPDFText_GetCharBox(IntPtr textPage, int index, out double left, out double right, out double bottom, out double top);

    /// <summary>Renders directly to a Windows device context (vector output on printers).</summary>
    [DllImport(Lib)]
    public static extern void FPDF_RenderPage(IntPtr hdc, IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);

    [DllImport(Lib)] public static extern IntPtr FPDFBitmap_Create(int width, int height, int alpha);
    [DllImport(Lib)] public static extern void FPDFBitmap_FillRect(IntPtr bitmap, int left, int top, int width, int height, uint color);
    [DllImport(Lib)] public static extern IntPtr FPDFBitmap_GetBuffer(IntPtr bitmap);
    [DllImport(Lib)] public static extern int FPDFBitmap_GetStride(IntPtr bitmap);
    [DllImport(Lib)] public static extern void FPDFBitmap_Destroy(IntPtr bitmap);

    [DllImport(Lib)]
    public static extern void FPDF_RenderPageBitmap(IntPtr bitmap, IntPtr page, int startX, int startY, int sizeX, int sizeY, int rotate, int flags);
}
