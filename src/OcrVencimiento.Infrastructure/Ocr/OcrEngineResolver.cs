using Microsoft.Extensions.Logging;
using OcrVencimiento.Application.Interfaces;

namespace OcrVencimiento.Infrastructure.Ocr;

/// <summary>
/// Resolves an IOcrEngine by name from all registered engines.
/// Falls back to the default engine if no name is specified.
/// </summary>
public sealed class OcrEngineResolver : IOcrEngineResolver
{
    private readonly Dictionary<string, IOcrEngine> _engines;
    private readonly ILogger<OcrEngineResolver> _logger;

    public string DefaultEngineName { get; }
    public IReadOnlyList<string> AvailableEngines { get; }

    public OcrEngineResolver(
        IEnumerable<IOcrEngine> engines,
        ILogger<OcrEngineResolver> logger,
        string defaultEngineName = "WindowsMediaOcr")
    {
        _logger = logger;
        _engines = new Dictionary<string, IOcrEngine>(StringComparer.OrdinalIgnoreCase);

        foreach (var engine in engines)
        {
            _engines[engine.EngineName] = engine;
            _logger.LogInformation("Registered OCR engine: {Name}", engine.EngineName);
        }

        // Set default — use the specified default, or fallback to the first registered engine
        if (_engines.ContainsKey(defaultEngineName))
        {
            DefaultEngineName = defaultEngineName;
        }
        else if (_engines.Count > 0)
        {
            DefaultEngineName = _engines.Keys.First();
            _logger.LogWarning("Default engine '{Default}' not found, using '{Actual}'",
                defaultEngineName, DefaultEngineName);
        }
        else
        {
            throw new InvalidOperationException("No OCR engines registered. At least one IOcrEngine must be available.");
        }

        AvailableEngines = _engines.Keys.ToList().AsReadOnly();
    }

    public IOcrEngine Resolve(string? engineName)
    {
        var name = engineName ?? DefaultEngineName;

        if (_engines.TryGetValue(name, out var engine))
            return engine;

        _logger.LogWarning("Engine '{Name}' not found, falling back to default '{Default}'", name, DefaultEngineName);
        return _engines[DefaultEngineName];
    }

    public IReadOnlyList<IOcrEngine> ResolveAll() => _engines.Values.ToList().AsReadOnly();
}
