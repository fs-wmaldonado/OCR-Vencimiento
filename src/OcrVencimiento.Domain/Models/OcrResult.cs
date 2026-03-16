namespace OcrVencimiento.Domain.Models;

/// <summary>
/// Immutable result of OCR processing on a product label image.
/// </summary>
public sealed class OcrResult
{
    public string? Lote { get; init; }
    public string? Fabricacion { get; init; }
    public string? Vencimiento { get; init; }
    public string RawText { get; init; } = string.Empty;
    public IReadOnlyList<BarcodeResult> Barcodes { get; init; } = [];
    public ConfidenceSummary Confidence { get; init; } = new();
    public double ElapsedSeconds { get; init; }
    public string StrategyUsed { get; init; } = "none";
}
