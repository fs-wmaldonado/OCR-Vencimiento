using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Interfaces;

/// <summary>
/// Client interface for communicating with the Python OCR microservice.
/// </summary>
public interface IPythonOcrClient
{
    /// <summary>
    /// Send an image to the Python service for OCR processing.
    /// Returns null if the service is unavailable or an error occurs.
    /// </summary>
    Task<OcrResult?> ProcessImageAsync(byte[] imageBytes, CancellationToken ct = default);

    /// <summary>
    /// Check whether the Python service is responding.
    /// </summary>
    Task<bool> IsAvailableAsync(CancellationToken ct = default);
}
