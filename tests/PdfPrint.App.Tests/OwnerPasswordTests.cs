using System.IO;
using System.Windows;
using PdfPrint.Core.Pdf;

namespace PdfPrint.App.Tests;

[Collection("UI")]
public class OwnerPasswordTests(UiThread ui)
{
    private const string Blocked = "print-blocked-owner-password-is-owner-test.pdf";

    [Fact]
    public Task Blocked_pdf_can_be_viewed_but_not_printed_until_unlocked() => ui.Run(async () =>
    {
        var main = new MainWindow { ShowActivated = false };
        main.Show();
        main.SelectFile(UiThread.Sample(Blocked));
        var entry = (FileEntry)main.FileList.SelectedItem;
        await UiThread.Until(() => !entry.IsLoading, "the file is read");

        Assert.True(entry.PrintBlocked);
        Assert.False(entry.IsOk);
        Assert.True(main.ViewButton.IsEnabled);
        Assert.False(main.PrintButton.IsEnabled);
        Assert.Equal(Visibility.Visible, main.PasswordButton.Visibility);
        Assert.Null(entry.PasswordForJob());

        Assert.NotNull(await entry.UnlockAsync(new PdfPassword("wrong")));
        Assert.True(entry.PrintBlocked);
        Assert.False(main.PrintButton.IsEnabled);

        Assert.Null(await entry.UnlockAsync(new PdfPassword("owner-test")));
        Assert.True(entry.IsOk);
        Assert.True(main.PrintButton.IsEnabled);
        Assert.Equal(Visibility.Collapsed, main.PasswordButton.Visibility);
        Assert.NotNull(entry.PasswordForJob());
        Assert.DoesNotContain("owner-test", entry.PasswordForJob()!.ToString());

        main.Close();
        Assert.Null(entry.PasswordForJob()); // forgotten with the window
    });
}
