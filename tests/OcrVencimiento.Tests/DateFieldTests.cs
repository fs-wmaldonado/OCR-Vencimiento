using FluentAssertions;
using OcrVencimiento.Domain.ValueObjects;
using Xunit;

namespace OcrVencimiento.Tests;

public class DateFieldTests
{
    // ── Create ────────────────────────────────────────────────────

    [Fact(DisplayName = "Create: valid month/year returns DateField")]
    public void Create_ValidMonthYear_ReturnsDateField()
    {
        var d = DateField.Create(6, 2025);
        d.Should().NotBeNull();
        d!.Month.Should().Be(6);
        d.Year.Should().Be(2025);
    }

    [Theory(DisplayName = "Create: invalid month returns null")]
    [InlineData(0)]
    [InlineData(13)]
    [InlineData(-1)]
    public void Create_InvalidMonth_ReturnsNull(int month)
    {
        DateField.Create(month, 2025).Should().BeNull();
    }

    [Theory(DisplayName = "Create: out-of-range year returns null")]
    [InlineData(1989)]
    [InlineData(2100)]
    public void Create_OutOfRangeYear_ReturnsNull(int year)
    {
        DateField.Create(6, year).Should().BeNull();
    }

    // ── Parse ─────────────────────────────────────────────────────

    [Fact(DisplayName = "Parse: MM/YYYY string parsed correctly")]
    public void Parse_ValidString_ReturnsDateField()
    {
        var d = DateField.Parse("03/2024");
        d.Should().NotBeNull();
        d!.Month.Should().Be(3);
        d.Year.Should().Be(2024);
    }

    [Theory(DisplayName = "Parse: invalid strings return null")]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("13/2024")]
    [InlineData("2024")]
    public void Parse_InvalidString_ReturnsNull(string? input)
    {
        DateField.Parse(input).Should().BeNull();
    }

    // ── Comparison ────────────────────────────────────────────────

    [Fact(DisplayName = "CompareTo: earlier date is less than later date")]
    public void CompareTo_EarlierDate_IsLessThan()
    {
        var earlier = DateField.Create(1, 2024)!;
        var later = DateField.Create(6, 2025)!;
        (earlier < later).Should().BeTrue();
        (later > earlier).Should().BeTrue();
    }

    [Fact(DisplayName = "CompareTo: same date equals zero")]
    public void CompareTo_SameDate_EqualsZero()
    {
        var a = DateField.Create(3, 2024)!;
        var b = DateField.Create(3, 2024)!;
        a.CompareTo(b).Should().Be(0);
        (a == b).Should().BeTrue();
    }

    // ── ToString ──────────────────────────────────────────────────

    [Fact(DisplayName = "ToString: returns MM/YYYY format")]
    public void ToString_ReturnsCanonicalFormat()
    {
        DateField.Create(1, 2024)!.ToString().Should().Be("01/2024");
    }

    // ── ToSortable ────────────────────────────────────────────────

    [Fact(DisplayName = "ToSortable: returns YYYYMM integer")]
    public void ToSortable_ReturnsYYYYMM()
    {
        DateField.Create(3, 2024)!.ToSortable().Should().Be(202403);
    }
}
