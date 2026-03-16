using Microsoft.Extensions.Logging;
using OcrVencimiento.Application.Interfaces;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace OcrVencimiento.Infrastructure.Preprocessing;

/// <summary>
/// Generates multiple preprocessed variants of an image for OCR.
/// Uses SixLabors.ImageSharp for cross-platform image processing.
/// </summary>
public sealed class ImageSharpPreprocessor : IImagePreprocessor
{
    private readonly ILogger<ImageSharpPreprocessor> _logger;
    private const int TargetWidth = 1600;

    public ImageSharpPreprocessor(ILogger<ImageSharpPreprocessor> logger)
    {
        _logger = logger;
    }

    public Task<IReadOnlyList<(string Name, byte[] ImageBytes)>> GenerateVariantsAsync(
        byte[] originalImageBytes,
        CancellationToken ct = default)
    {
        var variants = new List<(string, byte[])>();

        try
        {
            // Original (no processing)
            variants.Add(("original", originalImageBytes));

            // 1. Upscale + Sharpen — best for small text on labels
            variants.Add(("upscale_sharpen", ApplyTransform(originalImageBytes, img =>
            {
                UpscaleIfNeeded(img);
                img.Mutate(x => x.GaussianSharpen(3f));
            })));

            // 2. Grayscale + High contrast — removes colour noise
            variants.Add(("grayscale_contrast", ApplyTransform(originalImageBytes, img =>
            {
                UpscaleIfNeeded(img);
                img.Mutate(x => x.Grayscale().Contrast(1.5f));
            })));

            // 3. Invert — for light text on dark background
            variants.Add(("invert", ApplyTransform(originalImageBytes, img =>
            {
                UpscaleIfNeeded(img);
                img.Mutate(x => x.Grayscale().Invert());
            })));

            // 4. Adaptive binarization — high contrast B/W with threshold
            variants.Add(("adaptive_binarize", ApplyTransform(originalImageBytes, img =>
            {
                UpscaleIfNeeded(img);
                img.Mutate(x => x.Grayscale().Contrast(2.0f).BinaryThreshold(0.45f));
            })));

            // 5. Denoise + Sharpen — median-like blur to reduce noise, then sharpen
            variants.Add(("denoise_sharpen", ApplyTransform(originalImageBytes, img =>
            {
                UpscaleIfNeeded(img);
                img.Mutate(x => x.GaussianBlur(1.0f).GaussianSharpen(4f).Contrast(1.3f));
            })));

            // 6. High contrast B/W — extreme contrast then binarize
            variants.Add(("high_contrast_bw", ApplyTransform(originalImageBytes, img =>
            {
                UpscaleIfNeeded(img);
                img.Mutate(x => x.Grayscale().Contrast(3.0f).BinaryThreshold(0.5f));
            })));

            // 7. Brightness boost + grayscale — for dark/underexposed images
            variants.Add(("bright_gray", ApplyTransform(originalImageBytes, img =>
            {
                UpscaleIfNeeded(img);
                img.Mutate(x => x.Brightness(1.4f).Grayscale().Contrast(1.5f));
            })));

            _logger.LogDebug("Generated {Count} image variants", variants.Count);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Error generating variants, using original only");
            if (variants.Count == 0)
                variants.Add(("original", originalImageBytes));
        }

        return Task.FromResult<IReadOnlyList<(string, byte[])>>(variants);
    }

    private static void UpscaleIfNeeded(Image img)
    {
        if (img.Width < TargetWidth)
        {
            float scale = (float)TargetWidth / img.Width;
            img.Mutate(x => x.Resize((int)(img.Width * scale), (int)(img.Height * scale)));
        }
    }

    private static byte[] ApplyTransform(byte[] sourceBytes, Action<Image> transform)
    {
        using var image = Image.Load(sourceBytes);
        transform(image);
        using var ms = new MemoryStream();
        image.Save(ms, new PngEncoder());
        return ms.ToArray();
    }
}
