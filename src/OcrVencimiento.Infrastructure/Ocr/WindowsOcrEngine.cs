using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Microsoft.Extensions.Logging;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Domain.Models;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

using WinOcrResult = Windows.Media.Ocr.OcrResult;

namespace OcrVencimiento.Infrastructure.Ocr;

/// <summary>
/// OCR engine using Windows.Media.Ocr (same engine as Windows Snipping Tool / Photo Viewer).
/// GPU-accelerated natively by Windows. Supports multiple languages.
/// </summary>
public sealed class WindowsOcrEngine : IOcrEngine
{
    private readonly OcrEngine _spanishEngine;
    private readonly OcrEngine? _englishEngine;
    private readonly ILogger<WindowsOcrEngine> _logger;

    public string EngineName => "WindowsMediaOcr";

    public WindowsOcrEngine(ILogger<WindowsOcrEngine> logger)
    {
        _logger = logger;

        var esLang = new Windows.Globalization.Language("es");
        var enLang = new Windows.Globalization.Language("en");

        if (OcrEngine.IsLanguageSupported(esLang))
        {
            _spanishEngine = OcrEngine.TryCreateFromLanguage(esLang)
                ?? throw new InvalidOperationException("Failed to create Spanish OCR engine. Install the Spanish language pack in Windows Settings → Time & Language → Language.");
            _logger.LogInformation("Windows OCR: Spanish engine created");
        }
        else
        {
            _logger.LogWarning("Spanish not supported, falling back to English for primary engine");
            _spanishEngine = OcrEngine.TryCreateFromLanguage(enLang)
                ?? OcrEngine.TryCreateFromUserProfileLanguages()
                ?? throw new InvalidOperationException("No OCR language available");
        }

        if (OcrEngine.IsLanguageSupported(enLang))
        {
            _englishEngine = OcrEngine.TryCreateFromLanguage(enLang);
            _logger.LogInformation("Windows OCR: English engine created");
        }
    }

    public async Task<OcrRawOutput> RecognizeAsync(byte[] imageBytes, CancellationToken ct = default)
    {
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(imageBytes.AsBuffer());
        stream.Seek(0);

        var decoder = await BitmapDecoder.CreateAsync(stream);
        var bitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied);

        // Run both language engines in parallel for speed
        var detections = new List<OcrDetection>();
        var textParts = new List<string>();

        var esTask = _spanishEngine.RecognizeAsync(bitmap);
        var enTask = _englishEngine?.RecognizeAsync(bitmap);

        var esResult = await esTask;
        ExtractResults(esResult, detections, textParts);

        if (enTask is not null)
        {
            var enResult = await enTask;
            ExtractResults(enResult, detections, textParts);
        }

        // Deduplicate text lines (both engines may detect the same text)
        var uniqueLines = textParts.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        return new OcrRawOutput
        {
            RawText = string.Join("\n", uniqueLines),
            Detections = detections,
        };
    }

    private static void ExtractResults(WinOcrResult result, List<OcrDetection> detections, List<string> textParts)
    {
        foreach (var line in result.Lines)
        {
            textParts.Add(line.Text);
            foreach (var word in line.Words)
            {
                detections.Add(new OcrDetection
                {
                    Text = word.Text,
                    // Windows OCR doesn't provide per-word confidence, estimate from angle
                    Confidence = line.Words.Count > 0 ? 0.90 : 0.50,
                });
            }
        }
    }
}
