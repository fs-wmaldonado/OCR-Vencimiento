namespace OcrVencimiento.Application.Interfaces;

/// <summary>
/// Resolves an <see cref="IOcrEngine"/> by name from the available registered engines.
/// </summary>
public interface IOcrEngineResolver
{
    /// <summary>Get engine by name, or the default engine if name is null.</summary>
    IOcrEngine Resolve(string? engineName = null);

    /// <summary>Returns all registered engine instances.</summary>
    IReadOnlyList<IOcrEngine> ResolveAll();

    /// <summary>List all registered engine names.</summary>
    IReadOnlyList<string> AvailableEngines { get; }

    /// <summary>The default engine name.</summary>
    string DefaultEngineName { get; }
}
