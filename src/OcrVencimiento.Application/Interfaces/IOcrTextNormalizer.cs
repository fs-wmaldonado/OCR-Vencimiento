namespace OcrVencimiento.Application.Interfaces;

/// <summary>
/// Normalizes raw OCR text to fix common engine-specific artefacts
/// before parsing strategies are applied.
/// </summary>
public interface IOcrTextNormalizer
{
    /// <summary>
    /// Returns a cleaned copy of <paramref name="rawText"/> with OCR
    /// artefacts corrected (e.g., ø→0, digit confusion, garbled years).
    /// </summary>
    string Normalize(string rawText);
}
