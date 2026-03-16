using System.Text;
using System.Text.RegularExpressions;
using OcrVencimiento.Application.Interfaces;

namespace OcrVencimiento.Application.Services;

/// <summary>
/// Fixes common OCR engine artefacts before strategies run.
/// Implements <see cref="IOcrTextNormalizer"/>.
/// </summary>
public sealed class OcrTextNormalizer : IOcrTextNormalizer
{
    /// <inheritdoc/>
    public string Normalize(string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
            return rawText;

        var text = rawText;

        // 1. ø/Ø → 0  (Windows OCR reads zeroes as ø)
        text = text.Replace('\u00f8', '0').Replace('\u00d8', '0');

        // 2. • → . (bullet dot used by some OCR)
        text = text.Replace('\u2022', '.').Replace('\u2023', '.');

        // 3. ¿ → remove (OCR artifact from inverted question mark)
        text = text.Replace("\u00bf", "");

        // 4. Line-start single letter + semicolon → colon  ("v;" → "v:")
        text = Regex.Replace(text, @"(?m)^([A-Za-z])\s*;", "$1:");

        // 5. u:/U: at line start → V:  (common V↔u OCR confusion)
        text = Regex.Replace(text, @"(?m)^[uU]\s*:", "V:");

        // 6. Fix OCR digit confusion in date-like patterns (IO/ZOZ6 → 10/2026)
        text = FixOcrDigitsInDates(text);

        // 7. Fix garbled years: "20? 7" → "2027", "20?7" → "2027"
        text = Regex.Replace(text, @"20\s*\?\s*(\d)", "202$1");

        // 8. Keywords stuck to dates: "CAD.06/2028" → "CAD. 06/2028", "VENC06" → "VENC 06"
        text = Regex.Replace(text,
            @"(LOT[E]?|FAB|MFG|EXP|VENC|CAD(?:UC)?|BATCH|V|F|L)\.?(\d{2}[/\-\.])",
            "$1: $2", RegexOptions.IgnoreCase);

        // 9. Double separators: "FAB::" → "FAB:", "VENC::  " → "VENC: "
        text = Regex.Replace(text, @"([:;])\s*\1+", "$1");

        // 10. Spaces inside dates: "0 1 / 2 0 2 4" → "01/2024", "0 6 / 2 5" → "06/25"
        text = FixSpacedDates(text);

        // 11. Dot as date separator: "03.2025" → "03/2025", "12.2024" → "12/2024"
        // Only when the pattern looks like a date (1-2 digits . 2-4 digits)
        text = Regex.Replace(text,
            @"(?<!\d)(\d{1,2})\.(\d{2,4})(?!\d)",
            m =>
            {
                var left = int.Parse(m.Groups[1].Value);
                var right = m.Groups[2].Value;
                // Only convert if left looks like a month (1-12) and right like year/day
                if (left >= 1 && left <= 12 && (right.Length == 4 || right.Length == 2))
                    return $"{m.Groups[1].Value}/{right}";
                return m.Value;
            });

        // 12. Letter A → 4 in numeric date context: "A2/2025" → "42/2025" → likely "02/2025"
        // More conservative: A→0 when followed by digit/separator in date pattern
        text = Regex.Replace(text,
            @"(?<![A-Za-z])A(\d[/\-]\d{2,4})",
            "0$1", RegexOptions.IgnoreCase);

        // 13. Fix slashes read as backslash or pipe
        text = text.Replace('\\', '/').Replace('|', '/');

        return text;
    }

    /// <summary>
    /// Fix letter→digit OCR confusion in patterns around date separators.
    /// </summary>
    private static string FixOcrDigitsInDates(string text)
    {
        return Regex.Replace(text,
            @"(?<![A-Za-z])([A-Za-z0-9]{1,2})\s*([/\-])\s*([A-Za-z0-9]{2,5})(?![A-Za-z0-9])",
            m =>
            {
                var left = OcrDigitFix(m.Groups[1].Value);
                var sep = m.Groups[2].Value;
                var right = OcrDigitFix(m.Groups[3].Value);
                var candidate = $"{left}{sep}{right}";
                if (Regex.IsMatch(candidate, @"^\d{1,2}[/\-]\d{2,4}$") ||
                    Regex.IsMatch(candidate, @"^\d{4}[/\-]\d{1,2}$"))
                    return candidate;
                return m.Value;
            });
    }

    /// <summary>
    /// Fix dates where OCR inserted spaces between each digit: "0 1 / 2 0 2 4" → "01/2024"
    /// </summary>
    private static string FixSpacedDates(string text)
    {
        // Pattern: digits separated by single spaces around a separator
        return Regex.Replace(text,
            @"(\d)\s+(\d)\s*[/\-]\s*(\d)\s+(\d)(?:\s+(\d)\s+(\d))?(?:\s+(\d)\s+(\d))?",
            m =>
            {
                var left = m.Groups[1].Value + m.Groups[2].Value;
                var right = m.Groups[3].Value + m.Groups[4].Value;
                if (m.Groups[5].Success) right += m.Groups[5].Value + m.Groups[6].Value;
                if (m.Groups[7].Success) right += m.Groups[7].Value + m.Groups[8].Value;
                return $"{left}/{right}";
            });
    }

    /// <summary>
    /// Map commonly OCR-confused letters to their digit equivalents.
    /// </summary>
    private static string OcrDigitFix(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            sb.Append(c switch
            {
                'O' or 'o' => '0',
                'z' or 'Z' => '2',
                'I' or 'l' => '1',
                'S' or 's' => '5',
                'B' => '8',
                'G' or 'g' => '6',
                'T' => '7',
                'q' => '9',
                _ => c
            });
        }
        return sb.ToString();
    }
}
