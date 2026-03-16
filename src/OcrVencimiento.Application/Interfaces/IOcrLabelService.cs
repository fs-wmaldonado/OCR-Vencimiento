using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Interfaces;

/// <summary>
/// Top-level orchestrator: receives an image and returns the final OcrResult.
/// This is the main entry point that the API controller calls.
/// </summary>
public interface IOcrLabelService
{
    /// <summary>
    /// Process an image using the specified mode and optional engine name.
    /// </summary>
    /// <param name="imageBytes">Raw image file bytes.</param>
    /// <param name="mode">What to extract: Label, Barcode, or All.</param>
    /// <param name="engineName">OCR engine name (null = default).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OcrResult> ProcessImageAsync(
        byte[] imageBytes,
        ProcessingMode mode = ProcessingMode.All,
        string? engineName = null,
        CancellationToken cancellationToken = default);
}
