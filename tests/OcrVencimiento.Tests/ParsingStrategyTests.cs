using FluentAssertions;
using OcrVencimiento.Application.Services;
using OcrVencimiento.Application.Strategies;
using Xunit;

namespace OcrVencimiento.Tests;

public class ParsingStrategyTests
{
    private readonly OcrTextNormalizer _normalizer = new();

    // ── ColumnFormatStrategy ──────────────────────────────────────

    [Fact(DisplayName = "ColumnFormat: header + value row extracts fields")]
    public void ColumnFormat_HeaderPlusValueRow_ExtractsFields()
    {
        var text = _normalizer.Normalize("LOTE    FAB     VENCE\n1234    01/24   06/25");
        var strategy = new ColumnFormatStrategy();
        var result = strategy.TryParse(text);
        result.Should().NotBeNull();
        result!.Lote.Should().NotBeNull();
    }

    [Fact(DisplayName = "ColumnFormat: no header returns null")]
    public void ColumnFormat_NoHeader_ReturnsNull()
    {
        var text = _normalizer.Normalize("just some random text here");
        new ColumnFormatStrategy().TryParse(text).Should().BeNull();
    }

    // ── PrefixFormatStrategy ──────────────────────────────────────

    [Fact(DisplayName = "PrefixFormat: LOTE/FAB/VENCE keywords extract all fields")]
    public void PrefixFormat_FullKeywords_ExtractsAllFields()
    {
        var text = _normalizer.Normalize("LOTE: 12345\nFABRICACION: 01/2024\nVENCIMIENTO: 01/2027");
        var strategy = new PrefixFormatStrategy();
        var result = strategy.TryParse(text);
        result.Should().NotBeNull();
        result!.Lote.Should().Be("12345");
        result.Fabricacion.Should().Be("01/2024");
        result.Vencimiento.Should().Be("01/2027");
    }

    [Fact(DisplayName = "PrefixFormat: M:/E: abbreviations extract dates")]
    public void PrefixFormat_MEAbbreviations_ExtractDates()
    {
        var text = _normalizer.Normalize("L: 25050\nM: 09/25\nE: 09/27");
        var strategy = new PrefixFormatStrategy();
        var result = strategy.TryParse(text);
        result.Should().NotBeNull();
        result!.Fabricacion.Should().Be("09/2025");
        result.Vencimiento.Should().Be("09/2027");
    }

    [Fact(DisplayName = "PrefixFormat: no keywords returns null")]
    public void PrefixFormat_NoKeywords_ReturnsNull()
    {
        var text = _normalizer.Normalize("just some numbers 12345");
        new PrefixFormatStrategy().TryParse(text).Should().BeNull();
    }

    // ── CrosslineFormatStrategy ───────────────────────────────────

    [Fact(DisplayName = "Crossline: keyword on one line, value on next")]
    public void Crossline_KeywordThenValue_ExtractsField()
    {
        var text = _normalizer.Normalize("EXP\n06/2026");
        var strategy = new CrosslineFormatStrategy();
        var result = strategy.TryParse(text);
        result.Should().NotBeNull();
        result!.Vencimiento.Should().Be("06/2026");
    }

    // ── IndividualFieldStrategy ───────────────────────────────────

    [Fact(DisplayName = "Individual: loose LOT keyword extracts lote")]
    public void Individual_LooseKeyword_ExtractsLote()
    {
        var text = _normalizer.Normalize("LOT 55555 EXP 12/2026");
        var strategy = new IndividualFieldStrategy();
        var result = strategy.TryParse(text);
        result.Should().NotBeNull();
        result!.HasAnyField.Should().BeTrue();
    }

    [Fact(DisplayName = "Individual: no recognisable labels returns null")]
    public void Individual_NoLabels_ReturnsNull()
    {
        var text = _normalizer.Normalize("hello world");
        new IndividualFieldStrategy().TryParse(text).Should().BeNull();
    }

    // ── Strategy Priority ordering ────────────────────────────────

    [Fact(DisplayName = "Strategies: priorities are strictly increasing")]
    public void Strategies_PrioritiesAreStrictlyIncreasing()
    {
        var strategies = new Application.Interfaces.IParsingStrategy[]
        {
            new ColumnFormatStrategy(),
            new FragmentedColumnStrategy(),
            new PrefixFormatStrategy(),
            new CrosslineFormatStrategy(),
            new IndividualFieldStrategy(),
        };

        for (int i = 1; i < strategies.Length; i++)
            strategies[i].Priority.Should().BeGreaterThan(strategies[i - 1].Priority);
    }
}
