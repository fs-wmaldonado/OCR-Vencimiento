using System.Text.RegularExpressions;
using OcrVencimiento.Application.Helpers;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Strategies;

/// <summary>
/// Strategy 2 — Detects prefix-style formats where a keyword and value
/// appear on the same line (e.g., "LOTE: 12345", "FAB: 01/2024").
/// Handles M:/E: single-letter prefixes and YYYY/MM reverse formats.
/// </summary>
public sealed class PrefixFormatStrategy : IParsingStrategy
{
    public int Priority => 30;
    public string Name => "PrefixFormat";

    private const string KwLote = @"\b(?:LOTE|LOT|BATCH|L)\b";
    private const string KwFab = @"\b(?:FABRICACION|FAB(?:RICACI[O0]N)?|MFG|MANUFACTUR[AE]?|FRE|FRB|F)\b\.?";
    private const string KwVenc = @"\b(?:VENCIMIENTO|VENCE|VENC|CAD(?:UC(?:IDAD|A)?)?|EXP(?:IRY|IRATION)?|V)\b\.?";

    public ParsedFields? TryParse(string normalizedText)
    {
        var flat = TextHelper.Flatten(normalizedText).ToUpperInvariant();
        string? lote = null, fab = null, venc = null;
        bool found = false;

        // Lote — alphanumeric
        var m = Regex.Match(flat, KwLote + @"\s*[:=.\-]?\s*#?\s*([A-Z0-9][A-Z0-9\-]*[A-Z0-9]|[A-Z0-9]{3,})");
        if (m.Success && Regex.IsMatch(m.Groups[1].Value, @"\d")
            && !LoteHelper.IsFalsePositiveContext(m.Value))
        { lote = m.Groups[1].Value; found = true; }

        // Fabricación — standard keywords + MM/YYYY
        m = Regex.Match(flat, KwFab + @"\s*[:=.\-]?\s*" + DateHelper.DatePattern);
        if (m.Success)
        {
            var d = DateHelper.NormaliseDate(m.Groups[1].Value, m.Groups[2].Value);
            if (d is not null) { fab = d; found = true; }
        }

        // Vencimiento — standard keywords + MM/YYYY
        m = Regex.Match(flat, KwVenc + @"\s*[:=.\-]?\s*" + DateHelper.DatePattern);
        if (m.Success)
        {
            var d = DateHelper.NormaliseDate(m.Groups[1].Value, m.Groups[2].Value);
            if (d is not null) { venc = d; found = true; }
        }

        // M: prefix for fabricación
        if (fab is null)
        {
            m = Regex.Match(flat, @"\bM\s*[:=.]\s*" + DateHelper.DatePattern);
            if (m.Success)
            {
                var d = DateHelper.NormaliseDate(m.Groups[1].Value, m.Groups[2].Value);
                if (d is not null) { fab = d; found = true; }
            }
        }

        // E: prefix for vencimiento
        if (venc is null)
        {
            m = Regex.Match(flat, @"\bE\s*[:=.]\s*" + DateHelper.DatePattern);
            if (m.Success)
            {
                var d = DateHelper.NormaliseDate(m.Groups[1].Value, m.Groups[2].Value);
                if (d is not null) { venc = d; found = true; }
            }
        }

        // YYYY/MM reverse format for fabricación
        if (fab is null)
        {
            m = Regex.Match(flat, KwFab + @"\s*[:=.\-]?\s*" + DateHelper.ReverseDatePattern);
            if (m.Success)
            {
                var d = DateHelper.NormaliseDate(m.Groups[2].Value, m.Groups[1].Value);
                if (d is not null) { fab = d; found = true; }
            }
        }

        // YYYY/MM reverse format for vencimiento
        if (venc is null)
        {
            m = Regex.Match(flat, KwVenc + @"\s*[:=.\-]?\s*" + DateHelper.ReverseDatePattern);
            if (m.Success)
            {
                var d = DateHelper.NormaliseDate(m.Groups[2].Value, m.Groups[1].Value);
                if (d is not null) { venc = d; found = true; }
            }
        }

        return found ? new ParsedFields(lote, fab, venc) : null;
    }
}
