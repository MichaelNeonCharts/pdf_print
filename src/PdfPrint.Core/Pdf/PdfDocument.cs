using System.Runtime.InteropServices;
using static PdfPrint.Core.Pdf.PdfiumNative;

namespace PdfPrint.Core.Pdf;

public sealed class PdfLoadException(string message) : Exception(message);

/// <summary>A BGRA (32bpp, white background) rendering of a page.</summary>
public sealed record PageImage(int Width, int Height, int Stride, byte[] Pixels);

/// <summary>
/// A loaded PDF. Wraps PDFium; all native calls are serialised on <see cref="PdfiumNative.Sync"/>.
/// </summary>
public sealed class PdfDocument : IDisposable
{
    private IntPtr _doc;
    private IntPtr _buffer;
    private readonly (float W, float H)[] _sizes;

    public string FilePath { get; }
    public int PageCount => _sizes.Length;
    public bool CanPrint { get; }

    private PdfDocument(string path, IntPtr doc, IntPtr buffer, (float, float)[] sizes, bool canPrint)
    {
        FilePath = path;
        _doc = doc;
        _buffer = buffer;
        _sizes = sizes;
        CanPrint = canPrint;
    }

    public static PdfDocument Open(string path)
    {
        EnsureInitialised();

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new PdfLoadException($"Couldn't read '{Path.GetFileName(path)}': {ex.Message}");
        }

        // PDFium needs the buffer to stay alive (and unmoved) until the document is closed.
        IntPtr buffer = Marshal.AllocHGlobal(bytes.Length);
        Marshal.Copy(bytes, 0, buffer, bytes.Length);

        lock (Sync)
        {
            IntPtr doc = FPDF_LoadMemDocument64(buffer, (nuint)bytes.Length, null);
            if (doc == IntPtr.Zero)
            {
                uint err = FPDF_GetLastError();
                Marshal.FreeHGlobal(buffer);
                throw new PdfLoadException(err switch
                {
                    FPDF_ERR_PASSWORD => $"'{Path.GetFileName(path)}' is password-protected. Open it in a PDF viewer and print from there.",
                    FPDF_ERR_SECURITY => $"'{Path.GetFileName(path)}' uses an unsupported security handler.",
                    FPDF_ERR_FORMAT => $"'{Path.GetFileName(path)}' isn't a valid PDF or is damaged.",
                    _ => $"Couldn't open '{Path.GetFileName(path)}' (PDFium error {err}).",
                });
            }

            int count = FPDF_GetPageCount(doc);
            var sizes = new (float, float)[count];
            for (int i = 0; i < count; i++)
            {
                IntPtr page = FPDF_LoadPage(doc, i);
                if (page == IntPtr.Zero)
                {
                    sizes[i] = (595.28f, 841.89f); // fall back to A4; rendering will show blank
                    continue;
                }
                sizes[i] = (FPDF_GetPageWidthF(page), FPDF_GetPageHeightF(page));
                FPDF_ClosePage(page);
            }

            bool canPrint = (FPDF_GetDocPermissions(doc) & PERM_PRINT) != 0;
            return new PdfDocument(path, doc, buffer, sizes, canPrint);
        }
    }

    /// <summary>Page size in points, as displayed (CropBox, after /Rotate).</summary>
    public (double Width, double Height) PageSize(int index)
    {
        var (w, h) = _sizes[index];
        return (w, h);
    }

    /// <summary>Renders a page straight onto a device context (e.g. a printer HDC).</summary>
    public void RenderToDc(int index, IntPtr hdc, int x, int y, int width, int height, int rotation, bool greyscale)
    {
        int flags = FPDF_ANNOT | FPDF_PRINTING | (greyscale ? FPDF_GRAYSCALE : 0);
        lock (Sync)
        {
            IntPtr page = LoadPage(index);
            try { FPDF_RenderPage(hdc, page, x, y, width, height, rotation, flags); }
            finally { FPDF_ClosePage(page); }
        }
    }

    /// <summary>Renders a page into a BGRA bitmap of the given size (in pixels, after rotation).</summary>
    public PageImage RenderToImage(int index, int width, int height, int rotation, bool greyscale, bool forPrinting)
    {
        int flags = FPDF_ANNOT | (forPrinting ? FPDF_PRINTING : FPDF_LCD_TEXT) | (greyscale ? FPDF_GRAYSCALE : 0);
        lock (Sync)
        {
            IntPtr page = LoadPage(index);
            IntPtr bmp = FPDFBitmap_Create(width, height, 1);
            if (bmp == IntPtr.Zero)
            {
                FPDF_ClosePage(page);
                throw new OutOfMemoryException($"Couldn't allocate a {width}×{height} bitmap.");
            }
            try
            {
                FPDFBitmap_FillRect(bmp, 0, 0, width, height, 0xFFFFFFFF);
                FPDF_RenderPageBitmap(bmp, page, 0, 0, width, height, rotation, flags);
                int stride = FPDFBitmap_GetStride(bmp);
                var pixels = new byte[stride * height];
                Marshal.Copy(FPDFBitmap_GetBuffer(bmp), pixels, 0, pixels.Length);
                return new PageImage(width, height, stride, pixels);
            }
            finally
            {
                FPDFBitmap_Destroy(bmp);
                FPDF_ClosePage(page);
            }
        }
    }

    /// <summary>Renders a page to fit within a box, keeping aspect ratio (for thumbnails).</summary>
    public PageImage RenderThumbnail(int index, int maxWidth, int maxHeight)
    {
        var (w, h) = PageSize(index);
        double scale = Math.Min(maxWidth / w, maxHeight / h);
        return RenderToImage(index, Math.Max(1, (int)(w * scale)), Math.Max(1, (int)(h * scale)), 0, greyscale: false, forPrinting: false);
    }

    private IntPtr LoadPage(int index)
    {
        ObjectDisposedException.ThrowIf(_doc == IntPtr.Zero, this);
        IntPtr page = FPDF_LoadPage(_doc, index);
        if (page == IntPtr.Zero)
            throw new PdfLoadException($"Couldn't load page {index + 1} of '{Path.GetFileName(FilePath)}'.");
        return page;
    }

    public void Dispose()
    {
        lock (Sync)
        {
            if (_doc != IntPtr.Zero)
            {
                FPDF_CloseDocument(_doc);
                _doc = IntPtr.Zero;
            }
            if (_buffer != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(_buffer);
                _buffer = IntPtr.Zero;
            }
        }
    }
}
