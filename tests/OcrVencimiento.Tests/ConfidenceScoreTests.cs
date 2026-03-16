using FluentAssertions;
using OcrVencimiento.Domain.ValueObjects;
using Xunit;

namespace OcrVencimiento.Tests;

public class ConfidenceScoreTests
{
    [Fact(DisplayName = "Create: value within range preserved")]
    public void Create_ValueInRange_Preserved()
    {
        ConfidenceScore.Create(0.85).Value.Should().Be(0.85);
    }

    [Fact(DisplayName = "Create: value above 1 clamped to 1")]
    public void Create_AboveOne_ClampedToOne()
    {
        ConfidenceScore.Create(1.5).Value.Should().Be(1.0);
    }

    [Fact(DisplayName = "Create: negative value clamped to 0")]
    public void Create_Negative_ClampedToZero()
    {
        ConfidenceScore.Create(-0.5).Value.Should().Be(0.0);
    }

    [Fact(DisplayName = "Zero: returns 0.0 value")]
    public void Zero_ReturnsZero()
    {
        ConfidenceScore.Zero.Value.Should().Be(0.0);
    }

    [Fact(DisplayName = "ToString: returns formatted decimal")]
    public void ToString_ReturnsFormatted()
    {
        ConfidenceScore.Create(0.9).ToString().Should().Be("0.9000");
    }
}
