using System.Text.RegularExpressions;
using OcrVencimiento.Application.Helpers;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Strategies;

/// <summary>
/// Strategy 3 — Cross-line detection where a keyword appears on one
/// line and the corresponding value is on a nearby line (within ±4 lines).
/// </summary>
public sealed class CrosslineFormatStrategy : IParsingStrategy
{
    public int Priority => 40;
    public string Name => "CrosslineFormat";

    private const int LookRange = 4;

    public ParsedFields? TryParse(string normalizedText)
    {
        var lines = TextHelper.GetNonEmptyLines(normalizedText);
        string? lote = null, fab = null, venc = null;
        bool found = false;

        for (int i = 0; i < lines.Length; i++)
        {
            var upper = lines[i].ToUpperInvariant();

            // Lote keyword
            if (Regex.IsMatch(upper, @"\b(?:LOTE?|LOT|BATCH)") && LoteHelper.FindAlphaLote(lines[i]) is null)
            {
                for (int j = i + 1; j <= Math.Min(i + LookRange, lines.Length - 1); j++)
                {
                    var lot = LoteHelper.FindAlphaLote(lines[j]);
                    if (lot is not null && lote is null) { lote = lot; found = true; break; }
                }
                if (lote is null)
                {
                    for (int j = i - 1; j >= Math.Max(i - LookRange, 0); j--)
                    {
                        var lot = LoteHelper.FindAlphaLote(lines[j]);
                        if (lot is not null) { lote = lot; found = true; break; }
                    }
                }
            }

            // Fabricación keyword
            if (Regex.IsMatch(upper, @"\b(?:FAB|MFG|MANUFACTUR|FR[EB])") && DateHelper.NormaliseDateStr(lines[i]) is null)
            {
                for (int j = i + 1; j <= Math.Min(i + LookRange, lines.Length - 1); j++)
                {
                    var d = DateHelper.NormaliseDateStr(lines[j]);
                    if (d is not null && fab is null) { fab = d; found = true; break; }
                }
                if (fab is null)
                {
                    for (int j = i - 1; j >= Math.Max(i - LookRange, 0); j--)
                    {
                        var d = DateHelper.NormaliseDateStr(lines[j]);
                        if (d is not null) { fab = d; found = true; break; }
                    }
                }
            }

            // Vencimiento keyword
            if (Regex.IsMatch(upper, @"\b(?:VENC|CAD(?:UC)?|EXP(?:IR)?)") && DateHelper.NormaliseDateStr(lines[i]) is null)
            {
                for (int j = i + 1; j <= Math.Min(i + LookRange, lines.Length - 1); j++)
                {
                    var d = DateHelper.FindDateOrYear(lines[j]);
                    if (d is not null && venc is null) { venc = d; found = true; break; }
                }
                if (venc is null)
                {
                    for (int j = i - 1; j >= Math.Max(i - LookRange, 0); j--)
                    {
                        var d = DateHelper.FindDateOrYear(lines[j]);
                        if (d is not null) { venc = d; found = true; break; }
                    }
                }
            }
        }
        return found ? new ParsedFields(lote, fab, venc) : null;
    }
}
