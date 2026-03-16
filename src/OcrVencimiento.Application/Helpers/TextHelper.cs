using System.Text.RegularExpressions;

namespace OcrVencimiento.Application.Helpers;

/// <summary>
/// Pure helper methods for text manipulation used across strategies.
/// </summary>
public static class TextHelper
{
    // Classifiers for fragmented columns
    private static readonly Regex FabKw = new(@"\bFAB(?:RICACI[O0ÓO]N)?\.?\b|\bFR[EB]\.?\b|\bMFG\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex LoteKw = new(@"\b(?:LOTE?|LOT|BATCH)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex VenceKw = new(@"\b(?:VENC(?:IMIENTO|E)?|CAD(?:UC(?:IDAD|A)?)?|EXP(?:IRY|IRATION)?)\b\.?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Split text into non-empty, trimmed lines.
    /// </summary>
    public static string[] GetNonEmptyLines(string text) =>
        text.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();

    /// <summary>
    /// Flatten all lines into a single space-separated string.
    /// </summary>
    public static string Flatten(string text) =>
        string.Join(" ", text.Split('\n'));

    /// <summary>
    /// Classify a line as "fab", "lote", "vence" (for column-header strategies)
    /// or <c>null</c> if it doesn't match a keyword pattern.
    /// </summary>
    public static string? ClassifyLine(string line)
    {
        var stripped = line.Trim();
        if (stripped.Length == 0) return null;

        foreach (var (regex, key) in new[] { (FabKw, "fab"), (LoteKw, "lote"), (VenceKw, "vence") })
        {
            var m = regex.Match(stripped);
            if (!m.Success) continue;
            var clean = regex.Replace(stripped.ToUpperInvariant(), "").Trim(' ', ':', '=', '.', '-');
            if (clean.Length <= 5) return key;
        }
        return null;
    }
}
