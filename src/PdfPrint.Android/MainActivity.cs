using Android.Content;
using Android.Widget;
using Android.OS;

namespace PdfPrint.Droid;

/// <summary>The first screen: a button that opens Android's own file chooser.</summary>
[Activity(Name = "pdfprint.viewer.MainActivity", MainLauncher = true, Exported = true)]
public sealed class MainActivity : Activity
{
    private const int PickPdf = 1;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        SetContentView(Resource.Layout.home);
        FindViewById<Button>(Resource.Id.open)!.Click += (_, _) => Pick();
        FindViewById<Button>(Resource.Id.about)!.Click += (_, _) => StartActivity(new Intent(this, typeof(AboutActivity)));
    }

    private void Pick()
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("application/pdf");
        try
        {
            StartActivityForResult(intent, PickPdf);
        }
        catch (ActivityNotFoundException)
        {
            Toast.MakeText(this, Resource.String.no_picker, ToastLength.Long)!.Show();
        }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != PickPdf || resultCode != Result.Ok || data?.Data is not { } uri)
            return;
        var view = new Intent(this, typeof(ViewerActivity));
        view.SetData(uri);
        view.AddFlags(ActivityFlags.GrantReadUriPermission);
        StartActivity(view);
    }
}
