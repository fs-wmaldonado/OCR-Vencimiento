using Microsoft.Extensions.Logging;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Domain.Models;
using PaddleOCRSharp;

namespace OcrVencimiento.Infrastructure.Ocr;

/// <summary>
/// OCR engine using PaddleOCRSharp — high-accuracy deep-learning OCR from Baidu.
/// Includes built-in models (no extra download needed).
/// </summary>
public sealed class PaddleOcrEngine : IOcrEngine, IDisposable
{
    private readonly PaddleOCREngine _engine;
    private readonly ILogger<PaddleOcrEngine> _logger;
    private readonly object _lock = new();

    public string EngineName => "PaddleOCR";

    public PaddleOcrEngine(ILogger<PaddleOcrEngine> logger)
    {
        _logger = logger;

        // Use default models bundled with PaddleOCRSharp
        var parameter = new OCRParameter
        {
            numThread = Environment.ProcessorCount,
            Enable_mkldnn = 1,
            det_db_score_mode = 1,
            use_angle_cls = 1,
        };

        _engine = new PaddleOCREngine(null, parameter);
        _logger.LogInformation("PaddleOCR engine initialized ({Threads} threads, MKLDNN enabled)",
            parameter.numThread);
    }

    public Task<OcrRawOutput> RecognizeAsync(byte[] imageBytes, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            lock (_lock)
            {
                var result = _engine.DetectText(imageBytes);
                if (result == null || result.TextBlocks == null || result.TextBlocks.Count == 0)
                {
                    _logger.LogDebug("PaddleOCR: no text detected");
                    return new OcrRawOutput { RawText = string.Empty, Detections = [] };
                }

                var detections = new List<OcrDetection>();
                var lines = new List<string>();

                foreach (var block in result.TextBlocks)
                {
                    if (string.IsNullOrWhiteSpace(block.Text))
                        continue;

                    lines.Add(block.Text.Trim());
                    detections.Add(new OcrDetection
                    {
                        Text = block.Text.Trim(),
                        Confidence = Math.Round(block.Score, 4),
                    });
                }

                var rawText = string.Join("\n", lines);
                _logger.LogDebug("PaddleOCR: {BlockCount} blocks, textLen={TextLen}",
                    detections.Count, rawText.Length);

                return new OcrRawOutput
                {
                    RawText = rawText,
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
