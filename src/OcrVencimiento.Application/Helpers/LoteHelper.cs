using System.Text.RegularExpressions;

namespace OcrVencimiento.Application.Helpers;

/// <summary>
/// Pure helper methods for lote code detection and false-positive filtering.
/// </summary>
public static class LoteHelper
{
    // Keyword regexes for filtering out matches that are field labels, not values
    private static readonly Regex FabKw = new(@"\bFAB(?:RICACI[O0ÓO]N)?\.?\b|\bFR[EB]\.?\b|\bMFG\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LoteKw = new(@"\b(?:LOTE?|LOT|BATCH)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex VenceKw = new(@"\b(?:VENC(?:IMIENTO|E)?|CAD(?:UC(?:IDAD|A)?)?|EXP(?:IRY|IRATION)?)\b\.?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Finds a numeric lote code (3+ digits). Used as fallback.
    /// </summary>
    public static string? FindLote(string text)
    {
        if (IsFalsePositiveContext(text)) return null;

        var m = Regex.Match(text, @"\d{3,}");
        if (m.Success) return m.Value;

        // Collapse spaces between digits: "1 265" → "1265"
        var cleaned = Regex.Replace(text, @"(\d)\s+(\d)", "$1$2");
        m = Regex.Match(cleaned, @"\d{3,}");
        if (m.Success) return m.Value;

        return null;
    }

    /// <summary>
    /// Finds an alphanumeric lote code (e.g., "24A30", "SUF10897", "ABC-123").
    /// </summary>
    public static string? FindAlphaLote(string text)
    {
        if (IsFalsePositiveContext(text)) return null;

        var cleaned = text.Trim().TrimStart('#', ' ');

        var m = Regex.Match(cleaned, @"\b([A-Za-z0-9][A-Za-z0-9\-]*[A-Za-z0-9])\b");
        while (m.Success)
        {
            var val = m.Value;
            if (val.Length >= 3
                && Regex.IsMatch(val, @"\d")
                && DateHelper.NormaliseDateStr(val) is null
                && !LoteKw.IsMatch(val) && !FabKw.IsMatch(val) && !VenceKw.IsMatch(val))
                return val;
            m = m.NextMatch();
        }

        return FindLote(text);
    }

    /// <summary>
    /// Returns true if the text looks like address, registration, or other non-lote context.
    /// </summary>
    public static bool IsFalsePositiveContext(string text)
    {
        return Regex.IsMatch(text, @"\b(?:Postal|Apdo|Reg\.?|PBX|Tel[eé]?f?|R\.S\.|www\.|http|Hecho\s+en)", RegexOptions.IgnoreCase);
    }
}
