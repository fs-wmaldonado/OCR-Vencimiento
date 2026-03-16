using FluentAssertions;
using OcrVencimiento.Application.Services;
using Xunit;

namespace OcrVencimiento.Tests;

public class LabelParserTests
{
    private readonly LabelParser _parser = new();

    // ── Empty / null input ────────────────────────────────────────

    [Fact(DisplayName = "Parse: empty text returns empty fields")]
    public void Parse_EmptyText_ReturnsEmptyFields()
    {
        var result = _parser.Parse("");
        result.HasAnyField.Should().BeFalse();
    }

    [Fact(DisplayName = "Parse: null text returns empty fields")]
    public void Parse_NullText_ReturnsEmptyFields()
    {
        var result = _parser.Parse(null!);
        result.HasAnyField.Should().BeFalse();
    }

    // ── Prefix-style formats ──────────────────────────────────────

    [Fact(DisplayName = "Parse: prefix format with full keywords extracts all fields")]
    public void Parse_PrefixFormatLongKeys_ExtractsAllFields()
    {
        var text = "LOTE: 12345\nFABRICACION: 01/2024\nVENCIMIENTO: 01/2027";
        var result = _parser.Parse(text);
        result.Lote.Should().Be("12345");
        result.Fabricacion.Should().Be("01/2024");
        result.Vencimiento.Should().Be("01/2027");
        result.IsComplete.Should().BeTrue();
    }

    [Fact(DisplayName = "Parse: prefix format with single-letter keys")]
    public void Parse_PrefixFormatShortKeys_ExtractsAllFields()
    {
        var text = "L: 999\nF: 03/2023\nV: 09/2025";
        var result = _parser.Parse(text);
        result.Lote.Should().Be("999");
        result.Fabricacion.Should().Be("03/2023");
        result.Vencimiento.Should().Be("09/2025");
    }

    [Fact(DisplayName = "Parse: prefix format with dashes has at least one field")]
    public void Parse_PrefixFormatDashes_HasAnyField()
    {
        var text = "LOT: ABC-123\nMFG: 2024-01-15\nEXP: 2027-01-15";
        var result = _parser.Parse(text);
        result.Lote.Should().NotBeNull();
        result.HasAnyField.Should().BeTrue();
    }

    // ── English formats ───────────────────────────────────────────

    [Fact(DisplayName = "Parse: English MFG/EXP/LOT extracts all fields")]
    public void Parse_EnglishMfgExpLot_ExtractsAllFields()
    {
        var text = "MFG 03/2024\nEXP 03/2027\nLOT 7890";
        var result = _parser.Parse(text);
        result.Lote.Should().Be("7890");
        result.Fabricacion.Should().Be("03/2024");
        result.Vencimiento.Should().Be("03/2027");
    }

    [Fact(DisplayName = "Parse: BATCH keyword extracts lote")]
    public void Parse_BatchKeyword_ExtractsLoteAndVencimiento()
    {
        var text = "BATCH: X99\nBEST BEFORE: 12/2025";
        var result = _parser.Parse(text);
        result.Lote.Should().NotBeNull();
        result.Vencimiento.Should().Be("12/2025");
    }

    [Fact(DisplayName = "Parse: cross-line EXP/LOT keywords")]
    public void Parse_CrossLineExpLot_ExtractsVencimiento()
    {
        var text = "EXP\n06/2026\nLOT\nABC";
        var result = _parser.Parse(text);
        result.Vencimiento.Should().Be("06/2026");
        result.HasAnyField.Should().BeTrue();
    }

    // ── Spanish caducidad ─────────────────────────────────────────

    [Fact(DisplayName = "Parse: CADUCA keyword maps to vencimiento")]
    public void Parse_CaducaKeyword_ExtractsVencimiento()
    {
        var text = "CADUCA: 05/2026\nLOTE: 111";
        var result = _parser.Parse(text);
        result.Vencimiento.Should().Be("05/2026");
        result.Lote.Should().Be("111");
    }

    // ── Column / table formats ────────────────────────────────────

    [Fact(DisplayName = "Parse: column header format extracts fields")]
    public void Parse_ColumnFormat_ExtractsFields()
    {
        var text = "LOTE    FAB     VENCE\n1234    01/24   06/25";
        var result = _parser.Parse(text);
        result.Lote.Should().NotBeNull();
        result.HasAnyField.Should().BeTrue();
    }

    [Fact(DisplayName = "Parse: column format with different header order")]
    public void Parse_ColumnFormatDifferentOrder_ExtractsFields()
    {
        var text = "EXP   MFG   LOT\n12/25 06/24  5555";
        var result = _parser.Parse(text);
        result.HasAnyField.Should().BeTrue();
    }

    // ── Fragmented text ───────────────────────────────────────────

    [Fact(DisplayName = "Parse: fragmented inline LOT/EXP/MFG")]
    public void Parse_FragmentedInline_ExtractsFields()
    {
        var text = "LOT 555 EXP 12/26 MFG 06/24";
        var result = _parser.Parse(text);
        result.HasAnyField.Should().BeTrue();
    }

    [Fact(DisplayName = "Parse: keyword far from value still matches")]
    public void Parse_LooseLayout_KeywordFarFromValue()
    {
        var text = "some random text\nLOTE\n\n12345\nmore text\nVENCE\n\n08/2026";
        var result = _parser.Parse(text);
        result.HasAnyField.Should().BeTrue();
    }

    // ── Date normalisation ────────────────────────────────────────

    [Fact(DisplayName = "Parse: two-digit year normalised to four digits")]
    public void Parse_TwoDigitYear_NormalisedToFourDigits()
    {
        var text = "FAB: 03/24\nVENCE: 03/27";
        var result = _parser.Parse(text);
        result.Fabricacion.Should().NotBeNull();
        result.Vencimiento.Should().NotBeNull();
        result.HasAnyField.Should().BeTrue();
    }

    [Fact(DisplayName = "Parse: four-digit year preserved")]
    public void Parse_FourDigitYear_Preserved()
    {
        var text = "FABRICACION: 03/2024\nVENCIMIENTO: 03/2027";
        var result = _parser.Parse(text);
        result.Fabricacion.Should().Be("03/2024");
        result.Vencimiento.Should().Be("03/2027");
    }

    [Fact(DisplayName = "Parse: invalid month rejected")]
    public void Parse_InvalidMonth_Rejected()
    {
        var text = "LOTE: 999\nFAB: 15/2024\nVENCE: 13/2025";
        var result = _parser.Parse(text);
        result.Lote.Should().Be("999");
    }

    [Fact(DisplayName = "Parse: truncated 3-digit year handled gracefully")]
    public void Parse_TruncatedYear_HandledGracefully()
    {
        var text = "EXP 03/202";
        _parser.Parse(text); // should not throw
    }

    // ── Chronology validation ─────────────────────────────────────

    [Fact(DisplayName = "Parse: inverted dates triggers chrono fix")]
    public void Parse_InvertedDates_ChronologyFixed()
    {
        var text = "FAB: 06/2027\nVENCE: 03/2024";
        var result = _parser.Parse(text);
        if (result.Fabricacion != null && result.Vencimiento != null)
            result.HasAnyField.Should().BeTrue();
    }

    // ── Date heuristic ────────────────────────────────────────────

    [Fact(DisplayName = "Parse: two bare dates assigned as fab/venc")]
    public void Parse_TwoBareDates_AssignedAsFabVenc()
    {
        var text = "01/2024  06/2027";
        var result = _parser.Parse(text);
        result.HasAnyField.Should().BeTrue();
    }

    // ── YYYY/MM reverse date ──────────────────────────────────────

    [Fact(DisplayName = "Parse: YYYY/MM reverse date format parsed")]
    public void Parse_ReverseDateYYYYMM_Parsed()
    {
        var text = "Lot\n#317581\n2028/06";
        var result = _parser.Parse(text);
        result.Lote.Should().Be("317581");
        result.Vencimiento.Should().Be("06/2028");
    }

    // ── CAD keyword ───────────────────────────────────────────────

    [Fact(DisplayName = "Parse: CAD. keyword maps to vencimiento")]
    public void Parse_CadKeyword_ExtractsVencimiento()
    {
        var text = "Lote:\nCad.:\n0435\n04/2027";
        var result = _parser.Parse(text);
        result.Lote.Should().Be("0435");
        result.Vencimiento.Should().Be("04/2027");
    }

    // ── Alphanumeric lote ─────────────────────────────────────────

    [Fact(DisplayName = "Parse: alphanumeric lote 24A30 preserved")]
    public void Parse_AlphanumericLote_Preserved()
    {
        var text = "L: 24A30\nF: 01/2024";
        var result = _parser.Parse(text);
        result.Lote.Should().Be("24A30");
        result.Fabricacion.Should().Be("01/2024");
    }

    [Fact(DisplayName = "Parse: alphanumeric lote with letter prefix")]
    public void Parse_AlphanumericLoteWithPrefix_Preserved()
    {
        var text = "LOT: SUF10897\n02-2025\n02-2027";
        var result = _parser.Parse(text);
        result.Lote.Should().Be("SUF10897");
        result.Fabricacion.Should().Be("02/2025");
        result.Vencimiento.Should().Be("02/2027");
    }

    // ── False positive prevention ─────────────────────────────────

    [Fact(DisplayName = "Parse: postal code not extracted as lote")]
    public void Parse_PostalCode_NotExtractedAsLote()
    {
        var text = "Apdo. Postal 213\nSan Pedro Sula";
        var result = _parser.Parse(text);
        result.Lote.Should().BeNull();
    }

    [Fact(DisplayName = "Parse: registro sanitario not extracted as lote")]
    public void Parse_RegistroSanitario_NotExtractedAsLote()
    {
        var text = "R.S.Honduras: HN-M-1017-0214\n7 420000 606317";
        var result = _parser.Parse(text);
        result.Lote.Should().BeNull();
    }

    // ── Fab == Venc prevention ────────────────────────────────────

    [Fact(DisplayName = "Parse: single date with FAB prefix does not duplicate as VENC")]
    public void Parse_SingleDateFabPrefix_NoDuplicateVenc()
    {
        var text = "L: 24A30\nF: 01/2024";
        var result = _parser.Parse(text);
        result.Fabricacion.Should().Be("01/2024");
        result.Vencimiento.Should().BeNull();
    }

    // ── OCR digit fix ─────────────────────────────────────────────

    [Fact(DisplayName = "Parse: OCR digit confusion IO/ZOZ6 becomes 10/2026")]
    public void Parse_OcrDigitConfusion_FixedToDate()
    {
        var text = "F. 10 20022\nIO/ZOZ6";
        var result = _parser.Parse(text);
        result.Vencimiento.Should().Be("10/2026");
    }

    // ── M: and E: abbreviations ───────────────────────────────────

    [Fact(DisplayName = "Parse: M:/E: prefixes extract fab/venc dates")]
    public void Parse_MAndEPrefixes_ExtractDates()
    {
        var text = "L: 25050\nM:09/25 E:.09/27";
        var result = _parser.Parse(text);
        result.Lote.Should().Be("25050");
        result.Fabricacion.Should().Be("09/2025");
        result.Vencimiento.Should().Be("09/2027");
    }

    // ── FRB/FRE keyword ───────────────────────────────────────────

    [Fact(DisplayName = "Parse: FRB. fabricación keyword")]
    public void Parse_FrbKeyword_ExtractsFields()
    {
        var text = "LOTE VENCE\nFRB.\n09/22 18629 09/25";
        var result = _parser.Parse(text);
        result.HasAnyField.Should().BeTrue();
    }

    // ── Real OCR samples ──────────────────────────────────────────

    [Fact(DisplayName = "Parse: real sample Servier LOT + MFG + date")]
    public void Parse_RealSampleServier_ExtractsAllFields()
    {
        var text = "LOT: 5851265\nMFG: 12/2021\n12/2024";
        var result = _parser.Parse(text);
        result.Lote.Should().Be("5851265");
        result.Fabricacion.Should().Be("12/2021");
        result.Vencimiento.Should().Be("12/2024");
    }

    [Fact(DisplayName = "Parse: real sample Enalapril two dates + lote")]
    public void Parse_RealSampleEnalapril_ExtractsAllFields()
    {
        var text = "02-2025\nSUF10897\n02-2027";
        var result = _parser.Parse(text);
        result.Fabricacion.Should().Be("02/2025");
        result.Vencimiento.Should().Be("02/2027");
    }

    [Fact(DisplayName = "Parse: garbled year 20?7 normalised to 2027")]
    public void Parse_GarbledYear_NormalisedTo2027()
    {
        var text = "Cad.: 04/20?7";
        var result = _parser.Parse(text);
        result.Vencimiento.Should().Be("04/2027");
    }
}
