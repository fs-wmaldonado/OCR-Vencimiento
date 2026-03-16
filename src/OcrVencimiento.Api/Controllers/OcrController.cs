using Microsoft.AspNetCore.Mvc;
using OcrVencimiento.Application.DTOs;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Api.Controllers;

[ApiController]
[Route("api/ocr")]
public sealed class OcrController : ControllerBase
{
    private readonly IOcrLabelService _service;
    private readonly IOcrEngineResolver _engineResolver;
    private readonly IPythonOcrClient _pythonClient;
    private readonly ILogger<OcrController> _logger;

    private static readonly HashSet<string> AllowedTypes = ["image/jpeg", "image/png", "image/jpg", "application/octet-stream"];
    private static readonly HashSet<string> AllowedExtensions = [".jpg", ".jpeg", ".png"];
    private const long MaxFileSize = 10 * 1024 * 1024; // 10 MB

    public OcrController(IOcrLabelService service, IOcrEngineResolver engineResolver, IPythonOcrClient pythonClient, ILogger<OcrController> logger)
    {
        _service = service;
        _engineResolver = engineResolver;
        _pythonClient = pythonClient;
        _logger = logger;
    }

    /// <summary>
    /// List available OCR engines and the default.
    /// </summary>
    [HttpGet("engines")]
    [ProducesResponseType(typeof(EnginesResponse), 200)]
    public async Task<IActionResult> GetEngines()
    {
        var available = _engineResolver.AvailableEngines.ToList();
        if (available.Count > 1 && !available.Contains("Ensemble", StringComparer.OrdinalIgnoreCase))
            available.Add("Ensemble");

        // Add Python if available
        if (await _pythonClient.IsAvailableAsync())
            available.Add("Python");

        return Ok(new EnginesResponse
        {
            Current = _engineResolver.DefaultEngineName,
            Available = available,
        });
    }

    /// <summary>
    /// Check the status of the Python OCR microservice.
    /// </summary>
    [HttpGet("python-status")]
    [ProducesResponseType(200)]
    public async Task<IActionResult> GetPythonStatus()
    {
        var available = await _pythonClient.IsAvailableAsync();
        return Ok(new { available, service = "PythonOCR", url = "http://localhost:8000" });
    }

    /// <summary>
    /// Process a single product label image.
    /// mode: "label" (default), "barcode", or "all" — controls what extraction is performed.
    /// engine: optional engine name (e.g. "WindowsMediaOcr", "Tesseract", "PaddleOCR").
    /// </summary>
    [HttpPost("label")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(OcrResponse), 200)]
    [ProducesResponseType(typeof(ErrorResponse), 400)]
    [ProducesResponseType(typeof(ErrorResponse), 500)]
    public async Task<IActionResult> ProcessLabel(
        IFormFile file,
        [FromQuery] string mode = "all",
        [FromQuery] string? engine = null,
        CancellationToken ct = default)
    {
        // Validation
        if (file.Length == 0)
            return BadRequest(new ErrorResponse("File is empty"));

        if (file.Length > MaxFileSize)
            return BadRequest(new ErrorResponse($"File exceeds maximum size of {MaxFileSize / 1024 / 1024}MB"));

        if (!IsAllowedFile(file))
            return BadRequest(new ErrorResponse($"Content type '{file.ContentType}' not supported. Use JPEG or PNG."));

        if (!TryParseMode(mode, out var processingMode))
            return BadRequest(new ErrorResponse($"Invalid mode '{mode}'. Use 'label', 'barcode', or 'all'."));

        _logger.LogInformation("Processing image: {FileName} ({Size} bytes), mode={Mode}, engine={Engine}",
            file.FileName, file.Length, processingMode, engine ?? "default");

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms, ct);
        var imageBytes = ms.ToArray();

        var result = await _service.ProcessImageAsync(imageBytes, processingMode, engine, ct);

        return Ok(MapToResponse(result));
    }

    /// <summary>
    /// Process multiple product label images in a single request.
    /// </summary>
    [HttpPost("labels")]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(List<OcrResponse>), 200)]
    public async Task<IActionResult> ProcessMultipleLabels(
        List<IFormFile> files,
        [FromQuery] string mode = "all",
        [FromQuery] string? engine = null,
        CancellationToken ct = default)
    {
        if (files.Count == 0)
            return BadRequest(new ErrorResponse("No files provided"));

        if (!TryParseMode(mode, out var processingMode))
            return BadRequest(new ErrorResponse($"Invalid mode '{mode}'. Use 'label', 'barcode', or 'all'."));

        var results = new List<OcrResponse>();

        foreach (var file in files)
        {
            if (!IsAllowedFile(file))
            {
                results.Add(new OcrResponse { RawText = $"Skipped: unsupported type {file.ContentType}" });
                continue;
            }

            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            var result = await _service.ProcessImageAsync(ms.ToArray(), processingMode, engine, ct);

            results.Add(MapToResponse(result));
        }

        return Ok(results);
    }

    // ── Helpers ───────────────────────────────────────────────────

    private static bool IsAllowedFile(IFormFile file)
    {
        if (AllowedTypes.Contains(file.ContentType.ToLowerInvariant()))
            return true;

        var ext = Path.GetExtension(file.FileName)?.ToLowerInvariant() ?? "";
        return AllowedExtensions.Contains(ext);
    }

    private static bool TryParseMode(string mode, out ProcessingMode result)
    {
        result = mode.ToLowerInvariant() switch
        {
            "label" => ProcessingMode.Label,
            "barcode" => ProcessingMode.Barcode,
            "all" => ProcessingMode.All,
            _ => (ProcessingMode)(-1),
        };
        return (int)result >= 0;
    }

    private static OcrResponse MapToResponse(OcrResult result) => new()
    {
        Lote = result.Lote,
        Fabricacion = result.Fabricacion,
        Vencimiento = result.Vencimiento,
        RawText = result.RawText,
        Barcodes = result.Barcodes.Select(b => new BarcodeResponseItem
        {
            Format = b.Format,
            Value = b.Value,
            Confidence = b.Confidence,
        }).ToList(),
        Confidence = result.Confidence,
        ElapsedSeconds = result.ElapsedSeconds,
        StrategyUsed = result.StrategyUsed,
    };
}
