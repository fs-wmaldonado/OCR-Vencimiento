namespace OcrVencimiento.Application.Interfaces;

/// <summary>
/// Contract for image preprocessing before OCR.
/// Implement to apply scaling, denoising, contrast enhancement, etc.
/// </summary>
public interface IImagePreprocessor
{
    /// <summary>
    /// Generate multiple preprocessed variants of the input image.
    /// Each variant is a (name, bytes) tuple.
    /// </summary>
    Task<IReadOnlyList<(string Name, byte[] ImageBytes)>> GenerateVariantsAsync(
        byte[] originalImageBytes,
        CancellationToken cancellationToken = default);
}
