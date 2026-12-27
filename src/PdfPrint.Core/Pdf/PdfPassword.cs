namespace PdfPrint.Core.Pdf;

/// <summary>
/// An owner password the user typed. Held in memory only, for as long as it's needed. It never shows
/// its value through <see cref="ToString"/>, so it can't leak into a log or a message by accident.
/// </summary>
public sealed class PdfPassword(string value)
{
    private string? _value = value;

    /// <summary>The password, for PDFium only. Null once cleared.</summary>
    internal string? Value => _value;

    /// <summary>A separate copy, so that clearing one doesn't affect the other.</summary>
    public PdfPassword Copy() => new(_value ?? "");

    public void Clear() => _value = null;

    public override string ToString() => "(hidden)";
}
