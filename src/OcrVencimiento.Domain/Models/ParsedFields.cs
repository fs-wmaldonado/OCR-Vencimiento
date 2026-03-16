namespace OcrVencimiento.Domain.Models;

/// <summary>
/// Immutable value object representing the fields extracted from a product label.
/// Use <see cref="ParsedFieldsBuilder"/> to construct instances incrementally.
/// </summary>
public sealed record ParsedFields(
    string? Lote,
    string? Fabricacion,
    string? Vencimiento)
{
    /// <summary>Empty instance with all fields null.</summary>
    public static readonly ParsedFields Empty = new(null, null, null);

    public bool HasAnyField => Lote is not null || Fabricacion is not null || Vencimiento is not null;
    public bool IsComplete => Lote is not null && Fabricacion is not null && Vencimiento is not null;
}
