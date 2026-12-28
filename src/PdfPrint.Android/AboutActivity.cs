using Android.OS;
using Android.Widget;

namespace PdfPrint.Droid;

/// <summary>The version, the app's own licence and the notices of the parts it's built from.</summary>
[Activity(Name = "pdfprint.viewer.AboutActivity", Exported = false, Label = "@string/about")]
public sealed class AboutActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        // The notices are long, so they go in a list, which only lays out what's on the screen.
        var paragraphs = new List<string> { $"PDF View {AppVersion}" };
        foreach (string file in new[] { "LICENSE.txt", "THIRD-PARTY-NOTICES.txt" })
        {
            using var reader = new StreamReader(Assets!.Open(file));
            paragraphs.AddRange(reader.ReadToEnd().Replace("\r\n", "\n")
                .Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim('\n')));
        }

        var list = new ListView(this) { DividerHeight = 0, Divider = null };
        list.SetFitsSystemWindows(true);
        list.Adapter = new ArrayAdapter<string>(this, Resource.Layout.paragraph, paragraphs);
        SetContentView(list);
    }

    private string AppVersion => PackageManager!.GetPackageInfo(PackageName!, 0)!.VersionName!;
}
