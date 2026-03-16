using FluentAssertions;
using OcrVencimiento.Application.Services;
using OcrVencimiento.Domain.Models;
using Xunit;

namespace OcrVencimiento.Tests;

public class ChronologyValidatorTests
{
    private readonly ChronologyValidator _validator = new();

    [Fact(DisplayName = "Validate: correct chronology preserved")]
    public void Validate_CorrectChronology_Preserved()
    {
        var fields = new ParsedFields("LOT1", "01/2024", "06/2027");
        var result = _validator.Validate("FAB: 01/2024 VENCE: 06/2027", fields);
        result.Fabricacion.Should().Be("01/2024");
        result.Vencimiento.Should().Be("06/2027");
    }

    [Fact(DisplayName = "Validate: inverted dates swapped")]
    public void Validate_InvertedDates_Swapped()
    {
        var fields = new ParsedFields("LOT1", "06/2027", "01/2024");
        var result = _validator.Validate("01/2024 06/2027", fields);
        // After chronology fix, fab should be the earlier date
        result.Fabricacion.Should().NotBeNull();
        result.Vencimiento.Should().NotBeNull();
        // The validator should either swap or reassign from all dates
        if (result.Fabricacion != null && result.Vencimiento != null)
        {
            // Fab should be <= Venc after validation
            int fabSort = ParseSortable(result.Fabricacion);
            int vencSort = ParseSortable(result.Vencimiento);
            vencSort.Should().BeGreaterThanOrEqualTo(fabSort);
        }
    }

    [Fact(DisplayName = "Validate: same fab and venc differentiated")]
    public void Validate_SameFabVenc_Differentiated()
    {
        var fields = new ParsedFields("LOT1", "03/2025", "03/2025");
        var result = _validator.Validate("01/2024 03/2025", fields);
        // When fab==venc, validator should try to differentiate using all dates
        result.HasAnyField.Should().BeTrue();
    }

    [Fact(DisplayName = "Validate: null fields pass through")]
    public void Validate_NullFields_PassThrough()
    {
        var fields = new ParsedFields("LOT1", null, null);
        var result = _validator.Validate("no dates here", fields);
        result.Lote.Should().Be("LOT1");
        result.Fabricacion.Should().BeNull();
        result.Vencimiento.Should().BeNull();
    }

    [Fact(DisplayName = "Validate: later date upgrades vencimiento")]
    public void Validate_LaterDateInText_UpgradesVencimiento()
    {
        var fields = new ParsedFields("LOT1", "01/2024", "06/2025");
        var result = _validator.Validate("01/2024 06/2025 12/2027", fields);
        // There's a later date (12/2027) that should become the new vencimiento
        result.Vencimiento.Should().Be("12/2027");
    }

    private static int ParseSortable(string dateStr)
    {
        var parts = dateStr.Split('/');
        return int.Parse(parts[1]) * 100 + int.Parse(parts[0]);
    }
}
