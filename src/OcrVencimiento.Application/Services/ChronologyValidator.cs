using OcrVencimiento.Application.Helpers;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Services;

/// <summary>
/// Validates and corrects chronological ordering of parsed dates.
/// Also applies a date-heuristic fallback for missing dates.
/// </summary>
public sealed class ChronologyValidator : IChronologyValidator
{
    /// <inheritdoc/>
    public ParsedFields Validate(string rawText, ParsedFields fields)
    {
        // Apply date heuristic as last resort for missing dates
        fields = ApplyDateHeuristic(rawText, fields);

        // Chronological validation
        fields = ValidateChronology(rawText, fields);

        return fields;
    }

    // ── Date heuristic (earliest / latest) ───────────────────────

    private static ParsedFields ApplyDateHeuristic(string text, ParsedFields fields)
    {
        if (fields.Fabricacion is not null && fields.Vencimiento is not null) return fields;

        var dates = DateHelper.CollectAllDates(text);
        if (dates.Count == 0) return fields;

        var unique = dates.GroupBy(d => d.Sortable).Select(g => g.First()).ToList();
        var fab = fields.Fabricacion;
        var venc = fields.Vencimiento;

        if (unique.Count >= 2)
        {
            fab ??= unique[0].Normalised;
            venc ??= unique[^1].Normalised;
        }
        else if (unique.Count == 1)
        {
            var dateStr = unique[0].Normalised;
            if (venc is null && fab is null)
                venc = dateStr;
            else if (venc is null && fab != dateStr)
                venc = dateStr;
            else if (fab is null && venc != dateStr)
                fab = dateStr;
        }

        return new ParsedFields(fields.Lote, fab, venc);
    }

    // ── Chronological validation ─────────────────────────────────

    private static ParsedFields ValidateChronology(string text, ParsedFields fields)
    {
        int? fabS = DateHelper.DateToSortable(fields.Fabricacion);
        int? vencS = DateHelper.DateToSortable(fields.Vencimiento);
        var allDates = DateHelper.CollectAllDates(text);
        var unique = allDates.GroupBy(d => d.Sortable).Select(g => g.First()).ToList();

        // If fab == venc (same date), try to differentiate
        if (fabS.HasValue && vencS.HasValue && fabS.Value == vencS.Value)
        {
            if (unique.Count >= 2)
                return new ParsedFields(fields.Lote, unique[0].Normalised, unique[^1].Normalised);

            return new ParsedFields(fields.Lote, null, fields.Vencimiento);
        }

        // If venc < fab, reassign using all dates
        if (fabS.HasValue && vencS.HasValue && vencS.Value < fabS.Value)
        {
            if (unique.Count >= 2 && unique[^1].Sortable > unique[0].Sortable)
                return new ParsedFields(fields.Lote, unique[0].Normalised, unique[^1].Normalised);

            return new ParsedFields(fields.Lote, fields.Vencimiento, fields.Fabricacion);
        }

        // If there's a later date than current vencimiento
        if (vencS.HasValue && unique.Count > 0 && unique[^1].Sortable > vencS.Value)
        {
            var newFab = fields.Fabricacion ?? fields.Vencimiento;
            return new ParsedFields(fields.Lote, newFab, unique[^1].Normalised);
        }

        return fields;
    }
}
