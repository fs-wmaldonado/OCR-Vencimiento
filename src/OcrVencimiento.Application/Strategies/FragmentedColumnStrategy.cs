using OcrVencimiento.Application.Helpers;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Strategies;

/// <summary>
/// Strategy 1b — Detects fragmented column layouts where keywords
/// appear on consecutive lines followed by a block of values.
/// </summary>
public sealed class FragmentedColumnStrategy : IParsingStrategy
{
    public int Priority => 20;
    public string Name => "FragmentedColumn";

    public ParsedFields? TryParse(string normalizedText)
    {
        var lines = TextHelper.GetNonEmptyLines(normalizedText);
        if (lines.Length < 4) return null;

        var classifications = lines.Select(TextHelper.ClassifyLine).ToArray();

        for (int start = 0; start < lines.Length - 1; start++)
        {
            if (classifications[start] is null) continue;

            var kwSequence = new List<(int Idx, string Type)>();
            int j = start;
            while (j < lines.Length && classifications[j] is not null)
            {
                kwSequence.Add((j, classifications[j]!));
                j++;
            }
            if (kwSequence.Count < 2) continue;

            int valueStart = j;
            var values = new List<string>();
            for (int k = valueStart; k < Math.Min(valueStart + kwSequence.Count + 2, lines.Length); k++)
                values.Add(lines[k]);

            string? lote = null, fab = null, venc = null;
            bool found = false;

            for (int vi = 0; vi < kwSequence.Count && vi < values.Count; vi++)
            {
                var val = values[vi];
                switch (kwSequence[vi].Type)
                {
                    case "lote":
                        var lot = LoteHelper.FindAlphaLote(val);
                        if (lot is not null) { lote = lot; found = true; }
                        break;
                    case "fab":
                        var d1 = DateHelper.NormaliseDateStr(val);
                        if (d1 is not null) { fab = d1; found = true; }
                        break;
                    case "vence":
                        var d2 = DateHelper.NormaliseDateStr(val);
                        if (d2 is not null) { venc = d2; found = true; }
                        break;
                }
            }
            if (found) return new ParsedFields(lote, fab, venc);
        }
        return null;
    }
}
