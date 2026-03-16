namespace OcrVencimiento.Domain.Models;

/// <summary>
/// Raw output from an OCR engine before field extraction.
/// </summary>
public sealed class OcrRawOutput
{
    /// <summary>All detected text fragments joined by newline.</summary>
    public string RawText { get; init; } = string.Empty;

    /// <summary>Individual detections with bounding box info.</summary>
    public IReadOnlyList<OcrDetection> Detections { get; init; } = [];
}
