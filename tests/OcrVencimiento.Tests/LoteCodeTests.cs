using FluentAssertions;
using OcrVencimiento.Domain.ValueObjects;
using Xunit;

namespace OcrVencimiento.Tests;

public class LoteCodeTests
{
    // ── Create ────────────────────────────────────────────────────

    [Theory(DisplayName = "Create: valid codes return LoteCode")]
    [InlineData("12345")]
    [InlineData("ABC123")]
    [InlineData("24A30")]
    [InlineData("SUF10897")]
    public void Create_ValidCode_ReturnsLoteCode(string input)
    {
        var lc = LoteCode.Create(input);
        lc.Should().NotBeNull();
        lc!.Value.Should().Be(input);
    }

    [Theory(DisplayName = "Create: invalid codes return null")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("AB")]       // too short
    [InlineData("ABCDEF")]   // no digits
    public void Create_InvalidCode_ReturnsNull(string? input)
    {
        LoteCode.Create(input).Should().BeNull();
    }

    // ── CreateRelaxed ─────────────────────────────────────────────

    [Fact(DisplayName = "CreateRelaxed: short code with digit accepted")]
    public void CreateRelaxed_ShortCodeWithDigit_Accepted()
    {
        var lc = LoteCode.CreateRelaxed("A1");
        lc.Should().NotBeNull();
        lc!.Value.Should().Be("A1");
    }

    [Fact(DisplayName = "CreateRelaxed: no digits returns null")]
    public void CreateRelaxed_NoDigits_ReturnsNull()
    {
        LoteCode.CreateRelaxed("ABC").Should().BeNull();
    }

    // ── ToString ──────────────────────────────────────────────────

    [Fact(DisplayName = "ToString: returns the value")]
    public void ToString_ReturnsValue()
    {
        LoteCode.Create("12345")!.ToString().Should().Be("12345");
    }
}
