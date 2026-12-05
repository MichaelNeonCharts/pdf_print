using System.Globalization;
using System.Text;

namespace PdfPrint.Core.Tests;

/// <summary>Writes tiny PDFs for tests: each page is filled with a flat grey so it can be identified after printing.</summary>
internal static class TestPdf
{
    public const double A4W = 595.28, A4H = 841.89;

    /// <summary>Grey level (0-1) used for 1-based page <paramref name="n"/>: 0.1, 0.2, ... 0.9.</summary>
    public static double GreyFor(int n) => 0.1 * ((n - 1) % 9 + 1);

    /// <summary>Expected 8-bit pixel value for page n.</summary>
    public static int PixelFor(int n) => (int)Math.Round(GreyFor(n) * 255);

    public static string WriteA4(string dir, int pageCount, string name = "test.pdf") =>
        Write(Path.Combine(dir, name), Enumerable.Range(1, pageCount).Select(n => (A4W, A4H, GreyFor(n))).ToArray());

    public static string Write(string path, params (double W, double H, double Grey)[] pages)
    {
        var inv = CultureInfo.InvariantCulture;
        var objects = new List<string>
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "", // pages placeholder
        };
        var kids = new List<string>();
        foreach (var (w, h, grey) in pages)
        {
            int pageObj = objects.Count + 1;
            int contentObj = pageObj + 1;
            kids.Add($"{pageObj} 0 R");
            string content = string.Format(inv, "{0:0.###} g 0 0 {1:0.##} {2:0.##} re f", grey, w, h);
            objects.Add(string.Format(inv, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {0:0.##} {1:0.##}] /Contents {2} 0 R /Resources << >> >>", w, h, contentObj));
            objects.Add($"<< /Length {content.Length} >>\nstream\n{content}\nendstream");
        }
        objects[1] = $"<< /Type /Pages /Kids [{string.Join(" ", kids)}] /Count {pages.Length} >>";

        var sb = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (int i = 0; i < objects.Count; i++)
        {
            offsets.Add(sb.Length);
            sb.Append($"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        int xref = sb.Length;
        sb.Append($"xref\n0 {objects.Count + 1}\n0000000000 65535 f \n");
        foreach (var off in offsets)
            sb.Append($"{off:D10} 00000 n \n");
        sb.Append($"trailer\n<< /Size {objects.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");

        File.WriteAllText(path, sb.ToString(), Encoding.ASCII);
        return path;
    }
}

public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "PdfPrintTests", Guid.NewGuid().ToString("N"));
    public TempDir() => Directory.CreateDirectory(Path);
    public void Dispose()
    {
        try { Directory.Delete(Path, recursive: true); } catch { /* best effort */ }
    }
}
