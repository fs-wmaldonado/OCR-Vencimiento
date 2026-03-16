namespace OcrVencimiento.Application.Configuration;

/// <summary>
/// Configuration options for OCR processing.
/// Bound from appsettings.json section "Ocr".
/// </summary>
public sealed class OcrOptions
{
    public const string SectionName = "Ocr";

    /// <summary>
    /// Minimum confidence threshold (0.0–1.0). Detections below this are filtered out before parsing.
    /// Default: 0.3
    /// </summary>
    public double MinConfidence { get; set; } = 0.3;
}
