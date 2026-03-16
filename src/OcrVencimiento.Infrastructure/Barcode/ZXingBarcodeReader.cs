using Microsoft.Extensions.Logging;
using OcrVencimiento.Domain.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using ZXing;
using ZXing.ImageSharp;

using IBarcodeReaderApp = OcrVencimiento.Application.Interfaces.IBarcodeReader;

namespace OcrVencimiento.Infrastructure.Barcode;

/// <summary>
/// Barcode and QR code reader using ZXing.Net with ImageSharp.
/// Tries multiple image variants (original, rotated, grayscale) to maximize detection.
/// </summary>
public sealed class ZXingBarcodeReader : IBarcodeReaderApp
{
    private readonly ILogger<ZXingBarcodeReader> _logger;

    public ZXingBarcodeReader(ILogger<ZXingBarcodeReader> logger)
    {
        _logger = logger;
    }

    public async Task<List<BarcodeResult>> DetectAsync(byte[] imageBytes, CancellationToken ct = default)
    {
        return await Task.Run(() =>
        {
            var results = new Dictionary<string, BarcodeResult>(); // dedup by value

            try
            {
                using var image = Image.Load<Rgba32>(imageBytes);

                // Attempt 1: Original
                TryDecode(image, results);

                // Attempt 2: Grayscale
                if (results.Count == 0)
                {
                    using var gray = image.Clone(ctx => ctx.Grayscale());
                    TryDecode(gray, results);
                }

                // Attempt 3: Contrast-enhanced
                if (results.Count == 0)
                {
                    using var contrast = image.Clone(ctx => ctx.Grayscale().Contrast(1.8f));
                    TryDecode(contrast, results);
                }

                // Attempt 4-7: Rotations (90°, 180°, 270°) with early exit
                int[] rotations = [90, 180, 270];
                foreach (var angle in rotations)
                {
                    if (results.Count > 0) break;

                    using var rotated = image.Clone(ctx => ctx.Rotate(angle));
                    TryDecode(rotated, results);

                    // Also try contrast-enhanced rotation
                    if (results.Count == 0)
                    {
                        using var rotatedContrast = image.Clone(ctx => ctx.Rotate(angle).Grayscale().Contrast(1.8f));
                        TryDecode(rotatedContrast, results);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "ZXing barcode detection failed");
            }

            _logger.LogDebug("ZXing: found {Count} barcode(s)", results.Count);
            return results.Values.ToList();
        }, ct);
    }

    private void TryDecode(Image<Rgba32> image, Dictionary<string, BarcodeResult> results)
    {
        var reader = new ZXing.ImageSharp.BarcodeReader<Rgba32>()
        {
            AutoRotate = true,
            Options = new ZXing.Common.DecodingOptions
            {
                TryHarder = true,
                TryInverted = true,
                PossibleFormats = new List<BarcodeFormat>
                {
                    BarcodeFormat.EAN_13,
                    BarcodeFormat.EAN_8,
                    BarcodeFormat.CODE_128,
                    BarcodeFormat.CODE_39,
                    BarcodeFormat.QR_CODE,
                    BarcodeFormat.DATA_MATRIX,
                    BarcodeFormat.UPC_A,
                    BarcodeFormat.UPC_E,
                    BarcodeFormat.ITF,
                },
            }
        };

        var decoded = reader.DecodeMultiple(image);
        if (decoded == null) return;

        foreach (var result in decoded)
        {
            if (string.IsNullOrWhiteSpace(result.Text)) continue;

            // Deduplicate by value — keep highest confidence
            if (!results.ContainsKey(result.Text))
            {
                results[result.Text] = new BarcodeResult(
                    Format: result.BarcodeFormat.ToString(),
                    Value: result.Text,
                    Confidence: 1.0 // ZXing decoded = high confidence
                );
            }
        }
    }
}
