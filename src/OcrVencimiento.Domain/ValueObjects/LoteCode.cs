namespace OcrVencimiento.Domain.ValueObjects;

/// <summary>
/// Value Object representing a product lot/batch code.
/// Alphanumeric, must contain at least one digit, minimum 3 characters.
/// </summary>
public sealed record LoteCode
{
    public string Value { get; }

    private LoteCode(string value)
    {
        Value = value;
    }

    /// <summary>
    /// Creates a LoteCode with validation: non-empty, >= 3 chars, contains at least one digit.
    /// </summary>
    public static LoteCode? Create(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        var trimmed = value.Trim();
        if (trimmed.Length < 3) return null;
        if (!ContainsDigit(trimmed)) return null;

        return new LoteCode(trimmed);
    }

    /// <summary>
    /// Creates a LoteCode without the minimum-length constraint (for keyword-prefixed values).
    /// Still requires at least one digit.
    /// </summary>
    public static LoteCode? CreateRelaxed(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;

        var trimmed = value.Trim();
        if (trimmed.Length == 0) return null;
        if (!ContainsDigit(trimmed)) return null;

        return new LoteCode(trimmed);
    }

    public override string ToString() => Value;

    private static bool ContainsDigit(string s)
    {
        foreach (var c in s)
            if (char.IsDigit(c)) return true;
        return false;
    }
}
