namespace OcrVencimiento.Domain.ValueObjects;

/// <summary>
/// Value Object representing an OCR confidence score, clamped to [0.0, 1.0].
/// </summary>
public sealed record ConfidenceScore
{
    public double Value { get; }

    private ConfidenceScore(double value) => Value = value;

    /// <summary>
    /// Creates a ConfidenceScore clamped between 0.0 and 1.0.
    /// </summary>
    public static ConfidenceScore Create(double value)
        => new(Math.Clamp(value, 0.0, 1.0));

    public static ConfidenceScore Zero => new(0.0);

    public override string ToString() => Value.ToString("F4");
}
