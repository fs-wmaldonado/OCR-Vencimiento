using System.Text.RegularExpressions;

namespace OcrVencimiento.Application.Helpers;

/// <summary>
/// Pure helper methods for date normalisation, sorting and collection.
/// Shared across parsing strategies and the chronology validator.
/// </summary>
public static class DateHelper
{
    // ── Compiled patterns ────────────────────────────────────────

    public const string DatePattern = @"(\d{1,2})\s*[/\-\.]\s*(\d{2,4})";
    public const string ReverseDatePattern = @"(20\d{2})\s*[/\-\.]\s*(\d{1,2})";

    public static readonly Regex DateRe = new(DatePattern, RegexOptions.Compiled);
    public static readonly Regex ReverseDateRe = new(ReverseDatePattern, RegexOptions.Compiled);

    // ── Normalisation ────────────────────────────────────────────

    /// <summary>
    /// Normalise month/year strings into "MM/YYYY" format.
    /// Returns <c>null</c> when the combination is invalid.
    /// </summary>
    public static string? NormaliseDate(string monthStr, string yearStr)
    {
        var month = monthStr.PadLeft(2, '0');
        if (!int.TryParse(month, out int monthInt) || monthInt < 1 || monthInt > 12)
            return null;

        var year = yearStr;
        if (year.Length == 2)
        {
            int y = int.Parse(year);
            year = (y < 50 ? "20" : "19") + year;
        }
        else if (year.Length == 3)
        {
            year += "0"; // Truncated OCR: "202" → "2020"
        }

        if (!int.TryParse(year, out int yearInt) || yearInt < 1990 || yearInt > 2099)
            return null;

        return $"{month}/{year}";
    }

    /// <summary>
    /// Try to extract an MM/YYYY date from a raw string, handling
    /// both standard and reverse (YYYY/MM) formats.
    /// </summary>
    public static string? NormaliseDateStr(string raw)
    {
        // Check YYYY/MM reverse format first (e.g., "2028/06")
        var m = ReverseDateRe.Match(raw);
        if (m.Success)
        {
            var d = NormaliseDate(m.Groups[2].Value, m.Groups[1].Value);
            if (d is not null) return d;
        }

        // Standard MM/YYYY or MM-YY format
        m = DateRe.Match(raw);
        if (m.Success) return NormaliseDate(m.Groups[1].Value, m.Groups[2].Value);

        // Embedded date without separator: "0172027" → "01/2027", "122024" → "12/2024"
        m = Regex.Match(raw, @"(?<!\d)(\d{2})\d?(20[0-3]\d)(?!\d)");
        if (m.Success) return NormaliseDate(m.Groups[1].Value, m.Groups[2].Value);

        return null;
    }

    /// <summary>
    /// Convert "MM/YYYY" (or standalone "YYYY") to an integer for comparison.
    /// </summary>
    public static int? DateToSortable(string? dateStr)
    {
        if (dateStr is null) return null;
        var parts = dateStr.Split('/');
        if (parts.Length == 2 && int.TryParse(parts[1], out int y) && int.TryParse(parts[0], out int m))
            return y * 100 + m;
        if (parts.Length == 1 && dateStr.Length == 4 && int.TryParse(dateStr, out int year))
            return year * 100;
        return null;
    }

    /// <summary>
    /// Collect all dates from the text, sorted ascending by sortable value.
    /// </summary>
    public static List<(string Normalised, int Sortable)> CollectAllDates(string text)
    {
        var dates = new List<(string, int)>();

        foreach (Match m in DateRe.Matches(text))
        {
            var norm = NormaliseDate(m.Groups[1].Value, m.Groups[2].Value);
            if (norm is null) continue;
            var s = DateToSortable(norm);
            if (s.HasValue) dates.Add((norm, s.Value));
        }

        foreach (Match m in ReverseDateRe.Matches(text))
        {
            var norm = NormaliseDate(m.Groups[2].Value, m.Groups[1].Value);
            if (norm is null) continue;
            var s = DateToSortable(norm);
            if (s.HasValue && !dates.Any(d => d.Item2 == s.Value))
                dates.Add((norm, s.Value));
        }

        dates.Sort((a, b) => a.Item2.CompareTo(b.Item2));
        return dates;
    }

    /// <summary>
    /// Find a date or standalone year from text, including fuzzy patterns.
    /// </summary>
    public static string? FindDateOrYear(string text)
    {
        var d = NormaliseDateStr(text);
        if (d is not null) return d;

        // Fuzzy: "2027 04" or "2028 06" → YYYY MM space-separated
        var m = Regex.Match(text, @"\b(20\d{2})\s+(\d{1,2})\b");
        if (m.Success)
        {
            var fd = NormaliseDate(m.Groups[2].Value, m.Groups[1].Value);
            if (fd is not null) return fd;
        }

        var y = FindStandaloneYear(text);
        if (y is not null) return y;

        // Embedded date: e.g. "0882025" → "08/2025"
        m = Regex.Match(text, @"(\d{2})(20[2-3]\d)");
        if (m.Success)
        {
            int month = int.Parse(m.Groups[1].Value);
            if (month >= 1 && month <= 12)
                return $"{m.Groups[1].Value}/{m.Groups[2].Value}";
        }
        return null;
    }

    /// <summary>
    /// Find a standalone 4-digit year (20xx).
    /// </summary>
    public static string? FindStandaloneYear(string text)
    {
        var m = Regex.Match(text, @"\b(20\d{2})\b");
        if (m.Success) return m.Groups[1].Value;
        m = Regex.Match(text, @"(20[2-3]\d)(?:\D|$)");
        return m.Success ? m.Groups[1].Value : null;
    }
}
