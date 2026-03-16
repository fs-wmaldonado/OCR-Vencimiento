"""
Pydantic models for request/response schemas.
"""

from __future__ import annotations

from pydantic import BaseModel, Field


class OcrDetection(BaseModel):
    """A single text detection from OCR."""
    text: str = ""
    confidence: float = 0.0
    bbox: list[list[int]] = Field(default_factory=list)


class BarcodeItem(BaseModel):
    """A detected barcode/QR code."""
    format: str = ""
    value: str = ""
    confidence: float = 1.0


class ParsedFields(BaseModel):
    """Extracted label fields."""
    lote: str | None = None
    fabricacion: str | None = None
    vencimiento: str | None = None

    @property
    def is_complete(self) -> bool:
        return all([self.lote, self.fabricacion, self.vencimiento])

    @property
    def has_any(self) -> bool:
        return any([self.lote, self.fabricacion, self.vencimiento])


class ConfidenceSummary(BaseModel):
    """Confidence statistics."""
    mean: float = 0.0
    min: float = 0.0
    max: float = 0.0
    count: int = 0


class OcrResponse(BaseModel):
    """Full OCR processing response."""
    lote: str | None = None
    fabricacion: str | None = None
    vencimiento: str | None = None
    raw_text: str = ""
    barcodes: list[BarcodeItem] = Field(default_factory=list)
    confidence: ConfidenceSummary = Field(default_factory=ConfidenceSummary)
    elapsed_seconds: float = 0.0
    strategy_used: str = "PythonOCR"
    preprocessing_applied: list[str] = Field(default_factory=list)


class HealthResponse(BaseModel):
    """Health check response."""
    status: str = "ok"
    engine: str = "PaddleOCR"
    version: str = "1.0.0"
    paddle_available: bool = False
    pyzbar_available: bool = False
