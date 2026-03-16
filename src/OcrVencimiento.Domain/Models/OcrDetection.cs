namespace OcrVencimiento.Domain.Models;

/// <summary>
/// A single text detection from an OCR engine.
/// </summary>
public sealed class OcrDetection
{
    /// <summary>The recognized text fragment.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Engine-reported confidence for this detection (0.0–1.0).</summary>
    public double Confidence { get; init; }
}
