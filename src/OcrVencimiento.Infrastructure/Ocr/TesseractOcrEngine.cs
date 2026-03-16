using Microsoft.Extensions.Logging;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Domain.Models;
using Tesseract;

namespace OcrVencimiento.Infrastructure.Ocr;

/// <summary>
/// OCR engine using Tesseract 5 via InteropDotNet wrapper.
/// Uses Spanish + English trained data for best label coverage.
/// </summary>
public sealed class TesseractOcrEngine : IOcrEngine, IDisposable
{
    private readonly TesseractEngine _engine;
    private readonly ILogger<TesseractOcrEngine> _logger;
    private readonly object _lock = new();

    public string EngineName => "Tesseract";

    public TesseractOcrEngine(ILogger<TesseractOcrEngine> logger)
    {
        _logger = logger;

        // Resolve tessdata path relative to the executing assembly
        var assemblyDir = Path.GetDirectoryName(typeof(TesseractOcrEngine).Assembly.Location)!;
        var tessDataPath = Path.Combine(assemblyDir, "tessdata");

        if (!Directory.Exists(tessDataPath))
        {
            // Fallback: look in the Infrastructure project directory
            tessDataPath = Path.Combine(AppContext.BaseDirectory, "tessdata");
        }

        if (!Directory.Exists(tessDataPath))
            throw new DirectoryNotFoundException($"tessdata directory not found at: {tessDataPath}");

        // Use spa+eng for combined Spanish/English recognition
        var lang = File.Exists(Path.Combine(tessDataPath, "spa.traineddata")) ? "spa+eng" : "eng";
        _logger.LogInformation("Tesseract: using language={Lang}, dataPath={Path}", lang, tessDataPath);

        _engine = new TesseractEngine(tessDataPath, lang, EngineMode.Default);

        // Optimize for label text
        _engine.SetVariable("tessedit_char_whitelist", "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789.:/-() ");
    }

    public Task<OcrRawOutput> RecognizeAsync(byte[] imageBytes, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            // Tesseract is NOT thread-safe; serialize access
            lock (_lock)
            {
                using var pix = Pix.LoadFromMemory(imageBytes);
                using var page = _engine.Process(pix);

                var text = page.GetText()?.Trim() ?? string.Empty;
                var meanConfidence = page.GetMeanConfidence();

                var detections = new List<OcrDetection>();

                // Extract word-level details from the result iterator
                using var iter = page.GetIterator();
                if (iter != null)
                {
                    iter.Begin();
                    do
                    {
                        var word = iter.GetText(PageIteratorLevel.Word);
                        if (!string.IsNullOrWhiteSpace(word))
                        {
                            var conf = iter.GetConfidence(PageIteratorLevel.Word) / 100.0;
                            detections.Add(new OcrDetection
                            {
                                Text = word.Trim(),
                                Confidence = Math.Round(conf, 4),
                            });
                        }
                    } while (iter.Next(PageIteratorLevel.Word));
                }

                _logger.LogDebug("Tesseract: {WordCount} words, meanConf={MeanConf:P0}, textLen={TextLen}",
                    detections.Count, meanConfidence, text.Length);

                return new OcrRawOutput
                {
                    RawText = text,
                    Detections = detections,
                };
            }
        }, ct);
    }

    public void Dispose()
    {
        _engine.Dispose();
    }
}
