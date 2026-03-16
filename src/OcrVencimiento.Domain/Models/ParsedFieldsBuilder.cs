namespace OcrVencimiento.Domain.Models;

/// <summary>
/// Mutable builder for constructing <see cref="ParsedFields"/> incrementally.
/// Used by parsing strategies that populate fields across multiple passes.
/// </summary>
public sealed class ParsedFieldsBuilder
{
    public string? Lote { get; set; }
    public string? Fabricacion { get; set; }
    public string? Vencimiento { get; set; }

    public bool HasAnyField => Lote is not null || Fabricacion is not null || Vencimiento is not null;
    public bool IsComplete => Lote is not null && Fabricacion is not null && Vencimiento is not null;

    /// <summary>
    /// Merge non-null values from <paramref name="other"/> into this builder
    /// without overwriting already-set fields (first-wins).
    /// </summary>
    public void MergeWith(ParsedFields other)
    {
        Lote ??= other.Lote;
        Fabricacion ??= other.Fabricacion;
        Vencimiento ??= other.Vencimiento;
    }

    /// <summary>
    /// Creates an immutable <see cref="ParsedFields"/> from the current state.
    /// </summary>
    public ParsedFields Build() => new(Lote, Fabricacion, Vencimiento);
}
