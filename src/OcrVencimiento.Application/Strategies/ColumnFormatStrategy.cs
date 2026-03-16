using System.Text.RegularExpressions;
using OcrVencimiento.Application.Helpers;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Strategies;

/// <summary>
/// Strategy 1 — Detects column-header layouts where a header line
/// contains 2+ keywords (FAB, LOTE, VENC) and the next line has
/// the corresponding values in the same positional order.
/// </summary>
public sealed class ColumnFormatStrategy : IParsingStrategy
{
    public int Priority => 10;
    public string Name => "ColumnFormat";

    public ParsedFields? TryParse(string normalizedText)
    {
        var lines = TextHelper.GetNonEmptyLines(normalizedText);
        for (int idx = 0; idx < lines.Length; idx++)
        {
            var upper = lines[idx].ToUpperInvariant();
            bool hasFab = Regex.IsMatch(upper, @"\bFAB");
            bool hasLote = Regex.IsMatch(upper, @"\bLOTE?\b");
            bool hasVence = Regex.IsMatch(upper, @"\bVENC");

            int count = (hasFab ? 1 : 0) + (hasLote ? 1 : 0) + (hasVence ? 1 : 0);
            if (count < 2 || idx + 1 >= lines.Length) continue;

            var valLine = lines[idx + 1];
            var positions = new List<(int Pos, string Key)>();

            foreach (var (pattern, key) in new[] { (@"\bFAB", "fab"), (@"\bLOTE?\b", "lote"), (@"\bVENC", "vence") })
            {
                var m = Regex.Match(upper, pattern);
                if (m.Success) positions.Add((m.Index, key));
            }
            positions.Sort((a, b) => a.Pos.CompareTo(b.Pos));

            var tokens = valLine.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            string? lote = null, fab = null, venc = null;

            for (int i = 0; i < positions.Count && i < tokens.Length; i++)
            {
                var tok = tokens[i];
                switch (positions[i].Key)
                {
                    case "lote": lote = LoteHelper.FindAlphaLote(tok); break;
                    case "fab": fab = DateHelper.NormaliseDateStr(tok); break;
                    case "vence": venc = DateHelper.NormaliseDateStr(tok); break;
                }
            }
            return new ParsedFields(lote, fab, venc);
        }
        return null;
    }
}
