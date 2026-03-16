using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Interfaces;

/// <summary>
/// Contract for barcode detection engines.
/// Implement this to plug in ZXing, ZBar, or any other barcode library.
/// </summary>
public interface IBarcodeReader
{
    /// <summary>
    /// Detect and decode barcodes in the given image bytes.
    /// </summary>
    Task<List<BarcodeResult>> DetectAsync(byte[] imageBytes, CancellationToken ct = default);
}
