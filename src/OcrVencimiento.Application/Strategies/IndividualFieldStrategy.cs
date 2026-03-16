using System.Text.RegularExpressions;
using OcrVencimiento.Application.Helpers;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Strategies;

/// <summary>
/// Strategy 4 — Loose/individual fallback that searches the entire
/// flattened text for keyword→value patterns with relaxed proximity.
/// </summary>
public sealed class IndividualFieldStrategy : IParsingStrategy
{
    public int Priority => 50;
    public string Name => "IndividualField";

    public ParsedFields? TryParse(string normalizedText)
    {
        var flat = TextHelper.Flatten(normalizedText).ToUpperInvariant();
        string? lote = null, fab = null, venc = null;

        var m = Regex.Match(flat, @"(?:LOTE?|LOT|BATCH)\s*[^A-Z0-9]{0,5}([A-Z0-9\-]{3,})");
        if (m.Success && Regex.IsMatch(m.Groups[1].Value, @"\d") && !LoteHelper.IsFalsePositiveContext(m.Value))
            lote = m.Groups[1].Value;

        m = Regex.Match(flat, @"(?:FAB|MFG|MANUFACTUR|FR[EB])[^0-9]{0,15}" + DateHelper.DatePattern);
        if (m.Success)
        {
            var d = DateHelper.NormaliseDate(m.Groups[1].Value, m.Groups[2].Value);
            if (d is not null) fab = d;
        }

        m = Regex.Match(flat, @"(?:VENC|CAD(?:UC)?|EXP(?:IR)?)[^0-9]{0,15}" + DateHelper.DatePattern);
        if (m.Success)
        {
            var d = DateHelper.NormaliseDate(m.Groups[1].Value, m.Groups[2].Value);
            if (d is not null) venc = d;
        }

        var result = new ParsedFields(lote, fab, venc);
        return result.HasAnyField ? result : null;
    }
}
