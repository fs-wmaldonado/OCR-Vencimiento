using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OcrVencimiento.Application.Configuration;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Infrastructure.Python;

/// <summary>
/// HTTP client for communicating with the Python OCR microservice.
/// Uses <see cref="IHttpClientFactory"/> for resilient connections.
/// Automatically falls back gracefully when the service is unavailable.
/// </summary>
public sealed class HttpPythonOcrClient : IPythonOcrClient
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<HttpPythonOcrClient> _logger;
    private readonly bool _enabled;

    // Cache availability to avoid repeated failed health checks
    private volatile bool _lastKnownAvailable;
    private DateTime _lastHealthCheck = DateTime.MinValue;
    private static readonly TimeSpan HealthCheckInterval = TimeSpan.FromSeconds(30);

    public HttpPythonOcrClient(
        IHttpClientFactory httpClientFactory,
        IOptions<PythonServiceOptions> options,
        ILogger<HttpPythonOcrClient> logger)
    {
        _httpClient = httpClientFactory.CreateClient("PythonOcr");
        _logger = logger;
        _enabled = options.Value.Enabled;

        _httpClient.BaseAddress = new Uri(options.Value.BaseUrl.TrimEnd('/') + "/");
        _httpClient.Timeout = TimeSpan.FromSeconds(options.Value.TimeoutSeconds);
    }

    /// <inheritdoc/>
    public async Task<OcrResult?> ProcessImageAsync(byte[] imageBytes, CancellationToken ct = default)
    {
        if (!_enabled)
        {
            _logger.LogDebug("Python service disabled by configuration");
            return null;
        }

        if (!await IsAvailableAsync(ct))
        {
            _logger.LogDebug("Python service not available, skipping");
            return null;
        }

        try
        {
            using var content = new MultipartFormDataContent();
            var imageContent = new ByteArrayContent(imageBytes);
            imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            content.Add(imageContent, "file", "image.jpg");

            _logger.LogInformation("Sending image ({Size} bytes) to Python OCR service", imageBytes.Length);

            var response = await _httpClient.PostAsync("process", content, ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Python service returned {StatusCode}", response.StatusCode);
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(ct);
            var pythonResult = JsonSerializer.Deserialize<PythonOcrResponse>(json, _jsonOptions);

            if (pythonResult is null)
            {
                _logger.LogWarning("Failed to deserialize Python service response");
                return null;
            }

            _logger.LogInformation(
                "Python OCR result: Lote={Lote}, Fab={Fab}, Venc={Venc}, elapsed={Elapsed:F2}s",
                pythonResult.Lote ?? "-",
                pythonResult.Fabricacion ?? "-",
                pythonResult.Vencimiento ?? "-",
                pythonResult.ElapsedSeconds);

            return MapToOcrResult(pythonResult);
        }
        catch (TaskCanceledException ex) when (ex.InnerException is TimeoutException)
        {
            _logger.LogWarning("Python service request timed out");
            _lastKnownAvailable = false;
            return null;
        }
        catch (OperationCanceledException)
        {
            _logger.LogDebug("Python service request cancelled");
            return null;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "Python service request failed");
            _lastKnownAvailable = false;
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Unexpected error communicating with Python service");
            return null;
        }
    }

    /// <inheritdoc/>
    public async Task<bool> IsAvailableAsync(CancellationToken ct = default)
    {
        if (!_enabled)
            return false;

        // Use cached result if recent
        if (DateTime.UtcNow - _lastHealthCheck < HealthCheckInterval)
            return _lastKnownAvailable;

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(5));

            var response = await _httpClient.GetAsync("health", cts.Token);
            _lastKnownAvailable = response.IsSuccessStatusCode;
            _lastHealthCheck = DateTime.UtcNow;

            if (_lastKnownAvailable)
                _logger.LogDebug("Python service health check: OK");
            else
                _logger.LogDebug("Python service health check: {StatusCode}", response.StatusCode);
        }
        catch (Exception ex)
        {
            _logger.LogDebug("Python service health check failed: {Message}", ex.Message);
            _lastKnownAvailable = false;
            _lastHealthCheck = DateTime.UtcNow;
        }

        return _lastKnownAvailable;
    }

    // ── JSON options ─────────────────────────────────────────

    private static readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // ── Python response models ──────────────────────────────

    private sealed class PythonOcrResponse
    {
        public string? Lote { get; set; }
        public string? Fabricacion { get; set; }
        public string? Vencimiento { get; set; }
        public string RawText { get; set; } = string.Empty;
        public List<PythonBarcodeItem> Barcodes { get; set; } = [];
        public PythonConfidence Confidence { get; set; } = new();
        public double ElapsedSeconds { get; set; }
        public string StrategyUsed { get; set; } = string.Empty;
        public List<string> PreprocessingApplied { get; set; } = [];
    }

    private sealed class PythonBarcodeItem
    {
        public string Format { get; set; } = string.Empty;
        public string Value { get; set; } = string.Empty;
        public double Confidence { get; set; } = 1.0;
    }

    private sealed class PythonConfidence
    {
        public double Mean { get; set; }
        public double Min { get; set; }
        public double Max { get; set; }
        public int Count { get; set; }
    }

    // ── Mapping ─────────────────────────────────────────────

    private static OcrResult MapToOcrResult(PythonOcrResponse python) => new()
    {
        Lote = python.Lote,
        Fabricacion = python.Fabricacion,
        Vencimiento = python.Vencimiento,
        RawText = python.RawText,
        Barcodes = python.Barcodes.Select(b => new BarcodeResult(b.Format, b.Value, b.Confidence)).ToList(),
        Confidence = new ConfidenceSummary
        {
            Mean = python.Confidence.Mean,
            Min = python.Confidence.Min,
            Max = python.Confidence.Max,
            Count = python.Confidence.Count,
        },
        ElapsedSeconds = python.ElapsedSeconds,
        StrategyUsed = python.StrategyUsed,
    };
}
