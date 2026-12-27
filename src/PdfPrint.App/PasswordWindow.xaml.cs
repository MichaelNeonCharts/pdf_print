using System.Windows;
using PdfPrint.Core.Pdf;

namespace PdfPrint.App;

/// <summary>Asks for the owner password of a PDF whose author blocked printing.</summary>
public partial class PasswordWindow : Window
{
    private readonly FileEntry _entry;

    public PasswordWindow(FileEntry entry)
    {
        InitializeComponent();
        _entry = entry;
        Intro.Text = $"The author of {entry.Name} has blocked printing. Type the owner password to print it.";
        Loaded += (_, _) => Box.Focus();
    }

    private async void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (Box.Password.Length == 0)
            return;
        OkButton.IsEnabled = false;
        string? problem = await _entry.UnlockAsync(new PdfPassword(Box.Password));
        Box.Clear();
        OkButton.IsEnabled = true;
        if (!IsVisible)
            return; // cancelled meanwhile
        if (problem is null)
        {
            DialogResult = true;
            return;
        }
        ErrorText.Text = problem;
        ErrorText.Visibility = Visibility.Visible;
        Box.Focus();
    }
}
