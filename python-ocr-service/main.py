"""
Python OCR Microservice — FastAPI application.

Endpoints:
    POST /process     — Full OCR + barcode processing
    POST /preprocess  — Preprocessing only (returns enhanced image)
    POST /barcode     — Barcode detection only
    GET  /health      — Health check
"""

from __future__ import annotations

import io
import logging
import time

import cv2
import numpy as np
from fastapi import FastAPI, File, UploadFile, HTTPException
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import StreamingResponse

from models import OcrResponse, OcrDetection, BarcodeItem, ParsedFields as ParsedFieldsModel
from models import ConfidenceSummary, HealthResponse
from services import preprocessor, ocr_engine, barcode_reader, label_parser

# ── Logging ───────────────────────────────────────────────────

logging.basicConfig(
    level=logging.INFO,
    format="%(asctime)s [%(levelname)s] %(name)s: %(message)s",
)
logger = logging.getLogger("ocr-service")

# ── App ───────────────────────────────────────────────────────

app = FastAPI(
    title="Python OCR Service",
    description="Microservicio de OCR para etiquetas farmacéuticas (PaddleOCR + OpenCV + pyzbar)",
    version="1.0.0",
)

app.add_middleware(
    CORSMiddleware,
    allow_origins=["*"],
    allow_methods=["*"],
    allow_headers=["*"],
)

MAX_FILE_SIZE = 10 * 1024 * 1024  # 10 MB


# ── Endpoints ─────────────────────────────────────────────────

@app.post("/process", response_model=OcrResponse)
async def process_image(file: UploadFile = File(...)):
    """
    Full processing: preprocess → OCR → barcode → parse fields.
    """
    image_bytes = await _read_and_validate(file)
    start = time.perf_counter()

    # 1. Generate preprocessed variants
    variants = preprocessor.generate_variants(image_bytes)
    preprocessing_applied: list[str] = [v.name for v in variants]

    if not variants:
        raise HTTPException(status_code=400, detail="Failed to decode image")

    # 2. Run OCR on each variant and pick the best
    best_detections: list[ocr_engine.OcrDetectionResult] = []
    best_raw_text = ""
    best_fields = label_parser.ParsedFields()
    best_score = -1.0
    best_strategy = "none"

    for variant in variants:
        try:
            result = ocr_engine.recognize(variant.image)
            fields = label_parser.parse(result.raw_text)
            score = _score_result(result, fields)

            logger.debug(
                "Variant=%s Lote=%s Fab=%s Venc=%s Score=%.2f",
                variant.name,
                fields.lote or "-",
                fields.fabricacion or "-",
                fields.vencimiento or "-",
                score,
            )

            if score > best_score:
                best_score = score
                best_detections = result.detections
                best_raw_text = result.raw_text
                best_fields = fields
                best_strategy = variant.name

            if fields.is_complete:
                logger.info("Early exit: all fields found with variant %s", variant.name)
                break

        except Exception as e:
            logger.warning("Variant %s failed: %s", variant.name, e)

    # 3. Run barcode detection
    barcodes = barcode_reader.detect_barcodes(image_bytes)

    elapsed = time.perf_counter() - start

    # 4. Build response
    confidence_scores = [d.confidence for d in best_detections]
    confidence = ConfidenceSummary(
        mean=round(sum(confidence_scores) / len(confidence_scores), 4) if confidence_scores else 0.0,
        min=round(min(confidence_scores), 4) if confidence_scores else 0.0,
        max=round(max(confidence_scores), 4) if confidence_scores else 0.0,
        count=len(confidence_scores),
    )

    return OcrResponse(
        lote=best_fields.lote,
        fabricacion=best_fields.fabricacion,
        vencimiento=best_fields.vencimiento,
        raw_text=best_raw_text,
        barcodes=[
            BarcodeItem(format=b.format, value=b.value, confidence=b.confidence)
            for b in barcodes
        ],
        confidence=confidence,
        elapsed_seconds=round(elapsed, 3),
        strategy_used=f"PythonOCR:{best_strategy}",
        preprocessing_applied=preprocessing_applied,
    )


@app.post("/preprocess")
async def preprocess_image(file: UploadFile = File(...)):
    """
    Preprocess only — returns the enhanced image as JPEG.
    """
    image_bytes = await _read_and_validate(file)

    try:
        processed, steps = preprocessor.preprocess_full_pipeline(image_bytes)
    except ValueError as e:
        raise HTTPException(status_code=400, detail=str(e))

    _, encoded = cv2.imencode('.jpg', processed, [cv2.IMWRITE_JPEG_QUALITY, 95])
    return StreamingResponse(
        io.BytesIO(encoded.tobytes()),
        media_type="image/jpeg",
        headers={
            "X-Preprocessing-Steps": ",".join(steps),
        },
    )


@app.post("/barcode", response_model=list[BarcodeItem])
async def detect_barcode(file: UploadFile = File(...)):
    """
    Barcode detection only.
    """
    image_bytes = await _read_and_validate(file)
    barcodes = barcode_reader.detect_barcodes(image_bytes)
    return [
        BarcodeItem(format=b.format, value=b.value, confidence=b.confidence)
        for b in barcodes
    ]


@app.get("/health", response_model=HealthResponse)
async def health_check():
    """Health check endpoint."""
    paddle_ok = False
    try:
        paddle_ok = ocr_engine.is_available()
    except Exception:
        pass

    pyzbar_ok = barcode_reader.is_available()

    status = "ok" if paddle_ok else "degraded"
    return HealthResponse(
        status=status,
        engine="PaddleOCR",
        version="1.0.0",
        paddle_available=paddle_ok,
        pyzbar_available=pyzbar_ok,
    )


# ── Helpers ───────────────────────────────────────────────────

async def _read_and_validate(file: UploadFile) -> bytes:
    """Read and validate uploaded file."""
    content = await file.read()

    if len(content) == 0:
        raise HTTPException(status_code=400, detail="File is empty")

    if len(content) > MAX_FILE_SIZE:
        raise HTTPException(
            status_code=400,
            detail=f"File exceeds maximum size of {MAX_FILE_SIZE // (1024 * 1024)}MB",
        )

    # Validate image
    ct = (file.content_type or "").lower()
    if ct not in ("image/jpeg", "image/png", "image/jpg", "application/octet-stream"):
        ext = file.filename.rsplit(".", 1)[-1].lower() if file.filename else ""
        if ext not in ("jpg", "jpeg", "png"):
            raise HTTPException(
                status_code=400,
                detail=f"Unsupported content type: {ct}",
            )

    return content


def _score_result(
    ocr_result: ocr_engine.OcrEngineResult,
    fields: label_parser.ParsedFields,
) -> float:
    """Score an OCR result for selecting best variant."""
    score = 0.0
    if fields.lote:
        score += 10.0
    if fields.fabricacion:
        score += 10.0
    if fields.vencimiento:
        score += 10.0

    if ocr_result.detections:
        avg_conf = sum(d.confidence for d in ocr_result.detections) / len(ocr_result.detections)
        score += avg_conf

        combined = " ".join(d.text for d in ocr_result.detections).upper()
        keywords = ["LOT", "LOTE", "FAB", "MFG", "EXP", "VENC", "CADUC", "BATCH"]
        if any(kw in combined for kw in keywords):
            score += 1.0

    return score


# ── Entry point ──────────────────────────────────────────────

if __name__ == "__main__":
    import uvicorn
    uvicorn.run("main:app", host="0.0.0.0", port=8000, reload=True)
