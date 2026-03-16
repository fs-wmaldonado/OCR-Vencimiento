using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Interfaces;

/// <summary>
/// Validates and corrects chronological consistency of parsed date fields.
/// Ensures fabricación &lt; vencimiento and resolves ambiguities.
/// </summary>
public interface IChronologyValidator
{
    /// <summary>
    /// Returns a (possibly corrected) <see cref="ParsedFields"/> where
    /// dates satisfy chronological constraints.
    /// </summary>
    ParsedFields Validate(string rawText, ParsedFields fields);
}
