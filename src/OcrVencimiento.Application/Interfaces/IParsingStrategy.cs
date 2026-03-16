using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Interfaces;

/// <summary>
/// A strategy for extracting label fields from normalized OCR text.
/// Implementations are ordered by <see cref="Priority"/> (lower = tried first).
/// </summary>
public interface IParsingStrategy
{
    /// <summary>
    /// Lower values are tried first in the cascade.
    /// </summary>
    int Priority { get; }

    /// <summary>
    /// Display name of this strategy (for logging/diagnostics).
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Attempt to extract fields from the given normalized text.
    /// Returns <c>null</c> if the strategy cannot extract any fields.
    /// </summary>
    ParsedFields? TryParse(string normalizedText);
}
