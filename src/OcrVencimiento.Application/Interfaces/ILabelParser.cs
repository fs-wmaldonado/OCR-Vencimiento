using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Application.Interfaces;

/// <summary>
/// Contract for extracting structured fields (lote, fabricacion, vencimiento)
/// from raw OCR text.
/// </summary>
public interface ILabelParser
{
    ParsedFields Parse(string rawText);
}
