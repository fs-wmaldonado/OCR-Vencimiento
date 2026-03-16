namespace OcrVencimiento.Domain.Models;

/// <summary>
/// What to extract from the image.
/// </summary>
public enum ProcessingMode
{
    /// <summary>Only extract label text (lote, fabricacion, vencimiento).</summary>
    Label,

    /// <summary>Only detect and read barcodes.</summary>
    Barcode,

    /// <summary>Extract both label text and barcodes.</summary>
    All,
}
