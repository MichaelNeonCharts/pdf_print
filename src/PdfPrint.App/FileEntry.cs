using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PdfPrint.Core.Pdf;

namespace PdfPrint.App;

public sealed class FileEntry(string path) : INotifyPropertyChanged
{
    private int _pageCount;
    private string? _error;
    private ImageSource? _thumbnail;
    private bool _loading = true;

    public string Path { get; } = path;
    public string Name => System.IO.Path.GetFileName(Path);

    public int PageCount { get => _pageCount; private set { _pageCount = value; Changed(); Changed(nameof(Detail)); } }
    public string? Error { get => _error; private set { _error = value; Changed(); Changed(nameof(Detail)); Changed(nameof(IsOk)); } }
    public ImageSource? Thumbnail { get => _thumbnail; private set { _thumbnail = value; Changed(); } }
    public bool IsLoading { get => _loading; private set { _loading = value; Changed(); Changed(nameof(Detail)); Changed(nameof(IsOk)); } }
    public bool IsOk => !IsLoading && Error is null;

    public string Detail => IsLoading ? "Reading…" : Error ?? (PageCount == 1 ? "1 page" : $"{PageCount} pages");

    /// <summary>Reads page count and renders a thumbnail off the UI thread.</summary>
    public async Task LoadAsync()
    {
        try
        {
            var (count, image) = await Task.Run(() =>
            {
                using var pdf = PdfDocument.Open(Path);
                if (!pdf.CanPrint)
                    throw new PdfLoadException("Printing isn't allowed for this PDF.");
                return (pdf.PageCount, pdf.PageCount > 0 ? pdf.RenderThumbnail(0, 360, 360) : null);
            });

            PageCount = count;
            if (image is not null)
            {
                var bmp = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgra32, null, image.Pixels, image.Stride);
                bmp.Freeze();
                Thumbnail = bmp;
            }
        }
        catch (PdfLoadException ex)
        {
            Error = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = ex.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
