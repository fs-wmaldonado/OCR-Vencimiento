using FluentAssertions;
using OcrVencimiento.Application.Services;
using Xunit;

namespace OcrVencimiento.Tests;

public class OcrTextNormalizerTests
{
    private readonly OcrTextNormalizer _normalizer = new();

    [Fact(DisplayName = "Normalize: ø replaced with 0")]
    public void Normalize_OSlash_ReplacedWithZero()
    {
        _normalizer.Normalize("1ø/2ø25").Should().Contain("0");
    }

    [Fact(DisplayName = "Normalize: bullet dot replaced with period")]
    public void Normalize_BulletDot_ReplacedWithPeriod()
    {
        _normalizer.Normalize("Cad\u2022").Should().Contain(".");
    }

    [Fact(DisplayName = "Normalize: u: at line start becomes V:")]
    public void Normalize_LowercaseU_BecomesV()
    {
        _normalizer.Normalize("u: 03/2025").Should().StartWith("V:");
    }

    [Fact(DisplayName = "Normalize: garbled year 20?7 becomes 2027")]
    public void Normalize_GarbledYear_Fixed()
    {
        _normalizer.Normalize("Cad.: 04/20?7").Should().Contain("2027");
    }

    [Fact(DisplayName = "Normalize: IO/ZOZ6 OCR digit confusion fixed")]
    public void Normalize_OcrDigitConfusion_Fixed()
    {
        var result = _normalizer.Normalize("IO/ZOZ6");
        result.Should().Contain("10/2026");
    }

    [Fact(DisplayName = "Normalize: empty string returns empty")]
    public void Normalize_EmptyString_ReturnsEmpty()
    {
        _normalizer.Normalize("").Should().BeEmpty();
    }
}
