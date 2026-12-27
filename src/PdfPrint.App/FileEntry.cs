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
    private bool _printBlocked;
    private PdfPassword? _password;

    public string Path { get; } = path;
    public string Name => System.IO.Path.GetFileName(Path);

    public int PageCount { get => _pageCount; private set { _pageCount = value; Changed(); Changed(nameof(Detail)); } }
    public string? Error { get => _error; private set { _error = value; Changed(); Changed(nameof(Detail)); Changed(nameof(IsOk)); Changed(nameof(CanView)); } }
    public ImageSource? Thumbnail { get => _thumbnail; private set { _thumbnail = value; Changed(); } }
    public bool IsLoading { get => _loading; private set { _loading = value; Changed(); Changed(nameof(Detail)); Changed(nameof(IsOk)); Changed(nameof(CanView)); } }

    /// <summary>Ready to print.</summary>
    public bool IsOk => !IsLoading && Error is null;

    /// <summary>The author blocked printing and the owner password hasn't been given. It can still be viewed.</summary>
    public bool PrintBlocked { get => _printBlocked; private set { _printBlocked = value; Changed(); Changed(nameof(CanView)); } }

    public bool CanView => !IsLoading && (Error is null || PrintBlocked);

    /// <summary>A copy of the owner password for one print job, or null if none was needed.</summary>
    internal PdfPassword? PasswordForJob() => _password?.Copy();

    /// <summary>Forgets the password. Called when the file leaves the list.</summary>
    internal void Forget()
    {
        _password?.Clear();
        _password = null;
    }

    public string Detail => IsLoading ? "Reading…" : Error ?? (PageCount == 1 ? "1 page" : $"{PageCount} pages");

    /// <summary>Reads page count and renders a thumbnail off the UI thread.</summary>
    public async Task LoadAsync()
    {
        try
        {
            var (count, canPrint, image) = await Task.Run(() =>
            {
                using var pdf = PdfDocument.Open(Path);
                return (pdf.PageCount, pdf.CanPrint, pdf.PageCount > 0 ? pdf.RenderThumbnail(0, 360, 360) : null);
            });

            PageCount = count;
            if (!canPrint)
            {
                PrintBlocked = true;
                Error = "The author has blocked printing. You can view it, or enter the owner password to print.";
            }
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

    /// <summary>Tries the owner password on a print-blocked PDF.</summary>
    /// <returns>Null if printing is now allowed, otherwise what to tell the user.</returns>
    public async Task<string?> UnlockAsync(PdfPassword password)
    {
        try
        {
            bool canPrint = await Task.Run(() =>
            {
                using var pdf = PdfDocument.Open(Path, password);
                return pdf.CanPrint;
            });
            if (canPrint)
            {
                _password = password;
                PrintBlocked = false;
                Error = null;
                return null;
            }
            password.Clear();
            return "That password opens the PDF, but it isn't the owner password, so printing is still blocked.";
        }
        catch (PdfLoadException ex)
        {
            password.Clear();
            return ex.WrongPassword ? "That isn't the owner password for this PDF." : ex.Message;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
