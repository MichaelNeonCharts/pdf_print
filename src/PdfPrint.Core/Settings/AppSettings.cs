using System.Text.Json;
using System.Text.Json.Serialization;

namespace PdfPrint.Core.Settings;

public enum RenderMethod
{
    /// <summary>PDFium draws straight onto the printer's device context (sharpest, smallest spool).</summary>
    Vector,

    /// <summary>PDFium renders a bitmap at <see cref="AppSettings.BitmapDpi"/> which is then printed.</summary>
    Bitmap,
}

public sealed class AppSettings
{
    public string? LastPrinter { get; set; }

    /// <summary>The layout the user last chose, even if the printer in use at the time couldn't do it.</summary>
    public PrintMode LastMode { get; set; } = PrintMode.DuplexA4;

    public RenderMethod RenderMethod { get; set; } = RenderMethod.Vector;
    public int BitmapDpi { get; set; } = 600;

    /// <summary>
    /// Turn booklet back sides 180°. Escape hatch for drivers that flip short-edge duplex
    /// the opposite way. See docs/printer-oki-c811.md.
    /// </summary>
    public bool BookletFlipBackSides { get; set; }

    /// <summary>Paper source name per mode (e.g. "Tray 2"); null or missing means the printer's default.</summary>
    public Dictionary<PrintMode, string?> PaperSource { get; set; } = [];

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PdfPrint", "settings.json");

    public static AppSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Json) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            Logging.Log.Warn($"Couldn't read settings from {path}; using defaults. {ex.Message}");
        }
        return new AppSettings();
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logging.Log.Warn($"Couldn't save settings to {path}. {ex.Message}");
        }
    }
}
