using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Interfaces;

/// <summary>
/// Contract for any OCR engine implementation.
/// Implement this interface to plug in Windows.Media.Ocr, Tesseract, PaddleOCR, etc.
/// </summary>
public interface IOcrEngine
{
    /// <summary>Friendly name of this engine (e.g. "WindowsMediaOcr", "Tesseract").</summary>
    string EngineName { get; }

    /// <summary>
    /// Run OCR on a preprocessed image and return raw text + detections.
    /// </summary>
    /// <param name="imageBytes">Image as byte array (JPEG/PNG).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OcrRawOutput> RecognizeAsync(byte[] imageBytes, CancellationToken cancellationToken = default);
}
