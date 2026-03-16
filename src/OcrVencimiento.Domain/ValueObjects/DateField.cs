namespace OcrVencimiento.Domain.ValueObjects;

/// <summary>
/// Value Object representing an expiration or manufacturing date (month/year).
/// Immutable and comparable for chronological validation.
/// </summary>
public sealed record DateField : IComparable<DateField>
{
    public int Month { get; }
    public int Year { get; }

    private DateField(int month, int year)
    {
        Month = month;
        Year = year;
    }

    /// <summary>
    /// Creates a DateField from month and year values with validation.
    /// </summary>
    public static DateField? Create(int month, int year)
    {
        if (month < 1 || month > 12) return null;
        if (year < 1990 || year > 2099) return null;
        return new DateField(month, year);
    }

    /// <summary>
    /// Parses "MM/YYYY" formatted string into a DateField.
    /// </summary>
    public static DateField? Parse(string? dateStr)
    {
        if (string.IsNullOrWhiteSpace(dateStr)) return null;

        var parts = dateStr.Split('/');
        if (parts.Length != 2) return null;
        if (!int.TryParse(parts[0], out var month)) return null;
        if (!int.TryParse(parts[1], out var year)) return null;

        return Create(month, year);
    }

    /// <summary>
    /// Returns a sortable integer representation (YYYYMM).
    /// </summary>
    public int ToSortable() => Year * 100 + Month;

    /// <summary>
    /// Canonical string representation: "MM/YYYY".
    /// </summary>
    public override string ToString() => $"{Month:D2}/{Year}";

    public int CompareTo(DateField? other)
    {
        if (other is null) return 1;
        return ToSortable().CompareTo(other.ToSortable());
    }

    public static bool operator <(DateField left, DateField right) => left.CompareTo(right) < 0;
    public static bool operator >(DateField left, DateField right) => left.CompareTo(right) > 0;
    public static bool operator <=(DateField left, DateField right) => left.CompareTo(right) <= 0;
    public static bool operator >=(DateField left, DateField right) => left.CompareTo(right) >= 0;
}
