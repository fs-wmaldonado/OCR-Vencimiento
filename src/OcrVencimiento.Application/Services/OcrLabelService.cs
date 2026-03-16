using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OcrVencimiento.Application.Configuration;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Services;

/// <summary>
/// Orchestrator: receives an image, runs OCR and/or barcode detection
/// depending on the requested mode, and returns the combined result.
/// </summary>
public sealed class OcrLabelService : IOcrLabelService
{
    private readonly IOcrEngineResolver _engineResolver;
    private readonly IImagePreprocessor _preprocessor;
    private readonly ILabelParser _parser;
    private readonly IBarcodeReader _barcodeReader;
    private readonly IPythonOcrClient? _pythonClient;
    private readonly ILogger<OcrLabelService> _logger;
    private readonly double _minConfidence;

    public OcrLabelService(
        IOcrEngineResolver engineResolver,
        IImagePreprocessor preprocessor,
        ILabelParser parser,
        IBarcodeReader barcodeReader,
        ILogger<OcrLabelService> logger,
        IOptions<OcrOptions> ocrOptions,
        IPythonOcrClient? pythonClient = null)
    {
        _engineResolver = engineResolver;
        _preprocessor = preprocessor;
        _parser = parser;
        _barcodeReader = barcodeReader;
        _logger = logger;
        _minConfidence = ocrOptions.Value.MinConfidence;
        _pythonClient = pythonClient;
    }

    public async Task<OcrResult> ProcessImageAsync(
        byte[] imageBytes,
        ProcessingMode mode = ProcessingMode.All,
        string? engineName = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var isEnsemble = string.Equals(engineName, "Ensemble", StringComparison.OrdinalIgnoreCase);
        var usePython = string.Equals(engineName, "Python", StringComparison.OrdinalIgnoreCase);

        _logger.LogInformation("Processing mode={Mode}, engine={Engine}, ensemble={IsEnsemble}, python={UsePython}",
            mode, engineName ?? "default", isEnsemble, usePython);

        // ── If explicitly Python-only ────────────────────────
        if (usePython && _pythonClient is not null)
        {
            var pythonResult = await _pythonClient.ProcessImageAsync(imageBytes, ct);
            if (pythonResult is not null)
            {
                sw.Stop();
                return new OcrResult
                {
                    Lote = pythonResult.Lote,
                    Fabricacion = pythonResult.Fabricacion,
                    Vencimiento = pythonResult.Vencimiento,
                    RawText = pythonResult.RawText,
                    Barcodes = pythonResult.Barcodes,
                    Confidence = pythonResult.Confidence,
                    ElapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 3),
                    StrategyUsed = pythonResult.StrategyUsed,
                };
            }
            _logger.LogWarning("Python service unavailable, falling back to .NET");
        }

        // ── Run label OCR and/or barcode detection based on mode ─
        Task<LabelResult> labelTask = mode is ProcessingMode.Label or ProcessingMode.All
            ? (isEnsemble ? RunEnsembleLabelOcrAsync(imageBytes, ct) : RunLabelOcrAsync(imageBytes, _engineResolver.Resolve(engineName), ct))
            : Task.FromResult(LabelResult.Empty);

        Task<List<BarcodeResult>> barcodeTask = mode is ProcessingMode.Barcode or ProcessingMode.All
            ? RunBarcodeDetectionAsync(imageBytes, ct)
            : Task.FromResult(new List<BarcodeResult>());

        // Run Python in parallel with .NET if available and not explicitly disabled
        Task<OcrResult?> pythonTask = (_pythonClient is not null && !usePython && mode is ProcessingMode.Label or ProcessingMode.All)
            ? _pythonClient.ProcessImageAsync(imageBytes, ct)
            : Task.FromResult<OcrResult?>(null);

        await Task.WhenAll(labelTask, barcodeTask, pythonTask);

        var label = labelTask.Result;
        var barcodes = barcodeTask.Result;
        var pythonOcr = pythonTask.Result;

        // ── Merge Python result if available ─────────────────
        if (pythonOcr is not null && pythonOcr.Lote is not null || pythonOcr?.Fabricacion is not null || pythonOcr?.Vencimiento is not null)
        {
            label = MergePythonResult(label, pythonOcr);

            // Merge barcodes from Python
            if (pythonOcr.Barcodes.Count > 0)
            {
                var existingValues = barcodes.Select(b => $"{b.Format}:{b.Value}").ToHashSet();
                foreach (var pb in pythonOcr.Barcodes)
                {
                    var key = $"{pb.Format}:{pb.Value}";
                    if (!existingValues.Contains(key))
                    {
                        barcodes.Add(pb);
                        existingValues.Add(key);
                    }
                }
            }
        }

        sw.Stop();

        _logger.LogInformation(
            "Done: Lote={Lote}, Fab={Fab}, Venc={Venc}, Barcodes={BarcodeCount}, elapsed={Elapsed:F2}s, python={PythonUsed}",
            label.Fields.Lote ?? "-", label.Fields.Fabricacion ?? "-",
            label.Fields.Vencimiento ?? "-", barcodes.Count, sw.Elapsed.TotalSeconds,
            pythonOcr is not null);

        return new OcrResult
        {
            Lote = label.Fields.Lote,
            Fabricacion = label.Fields.Fabricacion,
            Vencimiento = label.Fields.Vencimiento,
            RawText = label.RawText,
            Barcodes = barcodes,
            Confidence = label.Confidence,
            ElapsedSeconds = Math.Round(sw.Elapsed.TotalSeconds, 3),
            StrategyUsed = label.StrategyUsed + (pythonOcr is not null ? "+Python" : ""),
        };
    }

    // ── Label OCR pipeline ──────────────────────────────────────

    private async Task<LabelResult> RunLabelOcrAsync(byte[] imageBytes, IOcrEngine engine, CancellationToken ct)
    {
        var variants = await _preprocessor.GenerateVariantsAsync(imageBytes, ct);

        OcrRawOutput bestOutput = new();
        ParsedFields bestFields = ParsedFields.Empty;
        double bestScore = -1;
        string bestStrategy = "none";

        foreach (var (name, bytes) in variants)
        {
            try
            {
                var output = await engine.RecognizeAsync(bytes, ct);

                // Apply confidence filtering: drop low-confidence detections
                var filtered = FilterLowConfidence(output);

                var fields = _parser.Parse(filtered.RawText);
                var score = ScoreResult(filtered, fields);

                _logger.LogDebug(
                    "Variant={Name}  Lote={Lote}  Fab={Fab}  Venc={Venc}  Score={Score:F2}",
                    name, fields.Lote ?? "-", fields.Fabricacion ?? "-",
                    fields.Vencimiento ?? "-", score);

                if (score > bestScore)
                {
                    bestScore = score;
                    bestOutput = filtered;
                    bestFields = fields;
                    bestStrategy = name;
                }

                if (fields.IsComplete)
                {
                    _logger.LogInformation("Early exit: all fields found with variant {Name}", name);
                    break;
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Variant {Name} failed", name);
            }
        }

        var confidences = bestOutput.Detections.Select(d => d.Confidence).ToList();
        var confidence = confidences.Count > 0
            ? new ConfidenceSummary
            {
                Mean = Math.Round(confidences.Average(), 4),
                Min = Math.Round(confidences.Min(), 4),
                Max = Math.Round(confidences.Max(), 4),
                Count = confidences.Count,
            }
            : new ConfidenceSummary();

        return new LabelResult(bestFields, bestOutput.RawText, confidence, $"{engine.EngineName}:{bestStrategy}");
    }

    // ── Ensemble OCR: all engines in parallel, merge best fields ─

    private async Task<LabelResult> RunEnsembleLabelOcrAsync(byte[] imageBytes, CancellationToken ct)
    {
        var allEngines = _engineResolver.ResolveAll();
        _logger.LogInformation("Ensemble mode: running {Count} engines in parallel", allEngines.Count);

        using var perEngineCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        perEngineCts.CancelAfter(TimeSpan.FromSeconds(30));

        var engineTasks = allEngines.Select(engine =>
            RunLabelOcrAsync(imageBytes, engine, perEngineCts.Token)
                .ContinueWith(t =>
                {
                    if (t.IsFaulted)
                    {
                        _logger.LogWarning(t.Exception, "Ensemble: engine {Engine} failed", engine.EngineName);
                        return LabelResult.Empty;
                    }
                    return t.Result;
                }, TaskScheduler.Default)
        ).ToList();

        var results = await Task.WhenAll(engineTasks);
        var validResults = results.Where(r => r.Fields.HasAnyField).ToList();

        if (validResults.Count == 0)
        {
            _logger.LogWarning("Ensemble: no engine produced any fields");
            // Return best raw text at least
            var bestByRaw = results.OrderByDescending(r => r.RawText.Length).FirstOrDefault() ?? LabelResult.Empty;
            return bestByRaw with { StrategyUsed = "Ensemble:none" };
        }

        // Merge fields: pick each field from the engine that found it with the best score
        var mergedLote = PickBestField(validResults, r => r.Fields.Lote);
        var mergedFab = PickBestField(validResults, r => r.Fields.Fabricacion);
        var mergedVenc = PickBestField(validResults, r => r.Fields.Vencimiento);

        var mergedFields = new ParsedFields(mergedLote, mergedFab, mergedVenc);

        // Combine raw text from all engines
        var allRawTexts = validResults.Select(r => $"[{r.StrategyUsed}]\n{r.RawText}");
        var combinedRaw = string.Join("\n---\n", allRawTexts);

        // Pick best confidence from results that contributed
        var allConfidences = validResults
            .Where(r => r.Confidence.Count > 0)
            .SelectMany(r => new[] { r.Confidence.Mean })
            .ToList();

        var ensembleConfidence = allConfidences.Count > 0
            ? new ConfidenceSummary
            {
                Mean = Math.Round(allConfidences.Average(), 4),
                Min = Math.Round(allConfidences.Min(), 4),
                Max = Math.Round(allConfidences.Max(), 4),
                Count = validResults.Sum(r => r.Confidence.Count),
            }
            : new ConfidenceSummary();

        var engines = string.Join("+", validResults.Select(r => r.StrategyUsed.Split(':')[0]).Distinct());
        var strategy = $"Ensemble({engines}):{validResults.Count}engines";

        _logger.LogInformation("Ensemble merge: Lote={Lote}, Fab={Fab}, Venc={Venc}",
            mergedLote ?? "-", mergedFab ?? "-", mergedVenc ?? "-");

        return new LabelResult(mergedFields, combinedRaw, ensembleConfidence, strategy);
    }

    /// <summary>
    /// Pick the best non-null value for a field from multiple engine results.
    /// Prefers the value from the result with the highest confidence.
    /// </summary>
    private static string? PickBestField(List<LabelResult> results, Func<LabelResult, string?> fieldSelector)
    {
        return results
            .Where(r => fieldSelector(r) is not null)
            .OrderByDescending(r => r.Confidence.Mean)
            .Select(fieldSelector)
            .FirstOrDefault();
    }

    // ── Barcode detection pipeline ──────────────────────────────

    /// <summary>
    /// Merges a Python OCR result with the .NET label result.
    /// Python results fill gaps or override lower-confidence .NET fields.
    /// </summary>
    private LabelResult MergePythonResult(LabelResult dotNetResult, OcrResult pythonResult)
    {
        var lote = dotNetResult.Fields.Lote ?? pythonResult.Lote;
        var fab = dotNetResult.Fields.Fabricacion ?? pythonResult.Fabricacion;
        var venc = dotNetResult.Fields.Vencimiento ?? pythonResult.Vencimiento;

        // If .NET had fields but Python has higher confidence, prefer Python
        if (pythonResult.Confidence.Mean > dotNetResult.Confidence.Mean + 0.05)
        {
            lote = pythonResult.Lote ?? dotNetResult.Fields.Lote;
            fab = pythonResult.Fabricacion ?? dotNetResult.Fields.Fabricacion;
            venc = pythonResult.Vencimiento ?? dotNetResult.Fields.Vencimiento;
        }

        var mergedFields = new ParsedFields(lote, fab, venc);

        // Combine confidence
        var avgConf = new[] { dotNetResult.Confidence.Mean, pythonResult.Confidence.Mean }
            .Where(c => c > 0)
            .ToList();

        var confidence = new ConfidenceSummary
        {
            Mean = avgConf.Count > 0 ? Math.Round(avgConf.Average(), 4) : 0,
            Min = Math.Min(
                dotNetResult.Confidence.Min > 0 ? dotNetResult.Confidence.Min : 1.0,
                pythonResult.Confidence.Min > 0 ? pythonResult.Confidence.Min : 1.0),
            Max = Math.Max(dotNetResult.Confidence.Max, pythonResult.Confidence.Max),
            Count = dotNetResult.Confidence.Count + pythonResult.Confidence.Count,
        };

        // Combine raw text
        var combinedRaw = string.IsNullOrEmpty(pythonResult.RawText)
            ? dotNetResult.RawText
            : $"{dotNetResult.RawText}\n---[Python]---\n{pythonResult.RawText}";

        var strategy = $"{dotNetResult.StrategyUsed}+Python";

        _logger.LogInformation(
            "Merged .NET+Python: Lote={Lote}, Fab={Fab}, Venc={Venc}",
            lote ?? "-", fab ?? "-", venc ?? "-");

        return new LabelResult(mergedFields, combinedRaw, confidence, strategy);
    }

    private async Task<List<BarcodeResult>> RunBarcodeDetectionAsync(byte[] imageBytes, CancellationToken ct)
    {
        try
        {
            var results = await _barcodeReader.DetectAsync(imageBytes, ct);
            _logger.LogInformation("Barcode detection found {Count} codes", results.Count);
            return results;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Barcode detection failed");
            return [];
        }
    }

    // ── Scoring ─────────────────────────────────────────────────

    /// <summary>Score weight for each extracted field.</summary>
    private const double FieldWeight = 10.0;

    /// <summary>Bonus when OCR text contains known label keywords.</summary>
    private const double KeywordBonus = 1.0;

    /// <summary>
    /// Filters out detections below <see cref="_minConfidence"/> and rebuilds raw text.
    /// </summary>
    private OcrRawOutput FilterLowConfidence(OcrRawOutput output)
    {
        if (_minConfidence <= 0 || output.Detections.Count == 0)
            return output;

        var kept = output.Detections.Where(d => d.Confidence >= _minConfidence).ToList();
        var dropped = output.Detections.Count - kept.Count;

        if (dropped > 0)
            _logger.LogDebug("Confidence filter: dropped {Dropped}/{Total} detections below {Min:F2}",
                dropped, output.Detections.Count, _minConfidence);

        if (kept.Count == 0)
            return output; // Don't filter everything — fallback to original

        return new OcrRawOutput
        {
            RawText = string.Join("\n", kept.Select(d => d.Text)),
            Detections = kept,
        };
    }

    private static double ScoreResult(OcrRawOutput output, ParsedFields fields)
    {
        double score = 0;
        if (fields.Lote is not null) score += FieldWeight;
        if (fields.Fabricacion is not null) score += FieldWeight;
        if (fields.Vencimiento is not null) score += FieldWeight;

        if (output.Detections.Count > 0)
        {
            score += output.Detections.Average(d => d.Confidence);
            if (HasLabelKeywords(output)) score += KeywordBonus;
        }

        return score;
    }

    private static bool HasLabelKeywords(OcrRawOutput output)
    {
        var combined = string.Join(" ", output.Detections.Select(d => d.Text)).ToUpperInvariant();
        string[] keywords = ["LOT", "LOTE", "FAB", "MFG", "EXP", "VENC", "CADUC", "BATCH"];
        return keywords.Any(kw => combined.Contains(kw, StringComparison.OrdinalIgnoreCase));
    }

    // ── Internal result ─────────────────────────────────────────

    private sealed record LabelResult(
        ParsedFields Fields,
        string RawText,
        ConfidenceSummary Confidence,
        string StrategyUsed)
    {
        public static LabelResult Empty => new(ParsedFields.Empty, string.Empty, new ConfidenceSummary(), "none");
    }
}
