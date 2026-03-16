namespace OcrVencimiento.Domain.Models;

/// <summary>
/// Immutable summary statistics about OCR confidence scores.
/// </summary>
public sealed record ConfidenceSummary
{
    public double Mean { get; init; }
    public double Min { get; init; }
    public double Max { get; init; }
    public int Count { get; init; }

    /// <summary>
    /// Creates a ConfidenceSummary from a list of confidence values.
    /// </summary>
    public static ConfidenceSummary FromScores(IReadOnlyList<double> scores)
    {
        if (scores.Count == 0) return new ConfidenceSummary();

        return new ConfidenceSummary
        {
            Mean = Math.Round(scores.Average(), 4),
            Min = Math.Round(scores.Min(), 4),
            Max = Math.Round(scores.Max(), 4),
            Count = scores.Count,
        };
    }
}
