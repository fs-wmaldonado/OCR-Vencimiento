using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.DTOs;

/// <summary>Response DTO for a single OCR processing result.</summary>
public sealed class OcrResponse
{
    public string? Lote { get; init; }
    public string? Fabricacion { get; init; }
    public string? Vencimiento { get; init; }
    public string RawText { get; init; } = string.Empty;
    public List<BarcodeResponseItem> Barcodes { get; init; } = [];
    public ConfidenceSummary Confidence { get; init; } = new();
    public double ElapsedSeconds { get; init; }
    public string StrategyUsed { get; init; } = string.Empty;
}

/// <summary>Response DTO for a single barcode detection.</summary>
public sealed class BarcodeResponseItem
{
    public string Format { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public double Confidence { get; init; }
}

/// <summary>Standard error response.</summary>
public sealed record ErrorResponse(string Error);

/// <summary>Response DTO for available OCR engines.</summary>
public sealed class EnginesResponse
{
    public string Current { get; init; } = string.Empty;
    public List<string> Available { get; init; } = [];
}
