namespace OcrVencimiento.Application.Configuration;

/// <summary>
/// Configuration for the Python OCR microservice connection.
/// Bound from appsettings <c>"PythonService"</c> section.
/// </summary>
public sealed class PythonServiceOptions
{
    public const string SectionName = "PythonService";

    /// <summary>Base URL of the Python service (e.g. "http://localhost:8000").</summary>
    public string BaseUrl { get; set; } = "http://localhost:8000";

    /// <summary>Whether the Python service integration is enabled.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Timeout in seconds for requests to the Python service.</summary>
    public int TimeoutSeconds { get; set; } = 30;
}
