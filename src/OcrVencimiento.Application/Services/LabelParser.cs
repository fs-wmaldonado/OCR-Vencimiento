using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Services;

/// <summary>
/// Orchestrates label field extraction by running a cascade of
/// <see cref="IParsingStrategy"/> implementations, then applying
/// chronological post-validation via <see cref="IChronologyValidator"/>.
/// </summary>
public sealed class LabelParser : ILabelParser
{
    private readonly IOcrTextNormalizer _normalizer;
    private readonly IReadOnlyList<IParsingStrategy> _strategies;
    private readonly IChronologyValidator _chronologyValidator;

    public LabelParser(
        IOcrTextNormalizer normalizer,
        IEnumerable<IParsingStrategy> strategies,
        IChronologyValidator chronologyValidator)
    {
        _normalizer = normalizer;
        _strategies = strategies.OrderBy(s => s.Priority).ToList();
        _chronologyValidator = chronologyValidator;
    }

    /// <summary>
    /// For backward compatibility: parameterless constructor uses default implementations.
    /// </summary>
    public LabelParser()
        : this(
            new OcrTextNormalizer(),
            DefaultStrategies(),
            new ChronologyValidator())
    {
    }

    public ParsedFields Parse(string rawText)
    {
        if (string.IsNullOrWhiteSpace(rawText))
            return ParsedFields.Empty;

        var normalizedText = _normalizer.Normalize(rawText);

        var builder = new ParsedFieldsBuilder();

        foreach (var strategy in _strategies)
        {
            var result = strategy.TryParse(normalizedText);
            if (result is null) continue;

            builder.MergeWith(result);

            if (builder.IsComplete) break;
        }

        return _chronologyValidator.Validate(normalizedText, builder.Build());
    }

    private static IEnumerable<IParsingStrategy> DefaultStrategies()
    {
        return
        [
            new Strategies.ColumnFormatStrategy(),
            new Strategies.FragmentedColumnStrategy(),
            new Strategies.PrefixFormatStrategy(),
            new Strategies.CrosslineFormatStrategy(),
            new Strategies.IndividualFieldStrategy(),
        ];
    }
}
