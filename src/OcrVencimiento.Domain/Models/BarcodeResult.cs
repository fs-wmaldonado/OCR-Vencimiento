namespace OcrVencimiento.Domain.Models;

/// <summary>
/// Immutable value representing a barcode detected in an image.
/// </summary>
public sealed record BarcodeResult(
    string Format,
    string Value,
    double Confidence
);
