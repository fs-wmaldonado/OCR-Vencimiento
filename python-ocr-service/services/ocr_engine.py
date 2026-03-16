"""
PaddleOCR engine wrapper — native Python for best accuracy.

Uses PP-OCRv4 with Spanish language model, angle classification,
and adaptive detection threshold retry.
"""

from __future__ import annotations

import logging
import os
from dataclasses import dataclass, field

import cv2
import numpy as np

# Disable MKL-DNN to avoid OneDNN compatibility issues with PaddlePaddle
os.environ.setdefault("FLAGS_use_mkldnn", "0")

logger = logging.getLogger(__name__)

# Lazy-loaded singleton
_ocr_instance = None


@dataclass
class OcrDetectionResult:
    """Single line detected by OCR."""
    text: str
    confidence: float
    bbox: list[list[int]] = field(default_factory=list)


@dataclass
class OcrEngineResult:
    """Complete OCR result."""
    detections: list[OcrDetectionResult]
    raw_text: str


def _get_ocr(det_db_thresh: float = 0.3):
    """Get or create PaddleOCR instance."""
    global _ocr_instance
    if _ocr_instance is None:
        try:
            from paddleocr import PaddleOCR
            _ocr_instance = PaddleOCR(
                use_angle_cls=True,
                lang='es',
                show_log=False,
                use_gpu=False,
                det_db_thresh=det_db_thresh,
                rec_batch_num=6,
                enable_mkldnn=False,
            )
            logger.info("PaddleOCR initialized (lang=es, angle_cls=True, det_db_thresh=%.2f)", det_db_thresh)
        except Exception as e:
            logger.error("Failed to initialize PaddleOCR: %s", e)
            raise
    return _ocr_instance


def recognize(image: np.ndarray, min_confidence: float = 0.3) -> OcrEngineResult:
    """
    Run PaddleOCR on a BGR image.

    Args:
        image: BGR numpy array
        min_confidence: minimum confidence threshold for filtering

    Returns:
        OcrEngineResult with detections and raw text
    """
    detections: list[OcrDetectionResult] = []

    # First attempt with default threshold
    result = _run_ocr(image)

    if result is None or len(result) == 0 or result[0] is None:
        # Retry with lower detection threshold
        logger.debug("First OCR pass empty, retrying with lower det_db_thresh=0.15")
        result = _run_ocr(image, det_db_thresh=0.15)

    if result is None or len(result) == 0 or result[0] is None:
        return OcrEngineResult(detections=[], raw_text="")

    for line in result[0]:
        if line is None:
            continue
        bbox_raw = line[0]
        text_conf = line[1]

        if text_conf is None or len(text_conf) < 2:
            continue

        text = str(text_conf[0]).strip()
        confidence = float(text_conf[1])

        if not text:
            continue

        # Convert bbox to int list
        bbox = [[int(p[0]), int(p[1])] for p in bbox_raw] if bbox_raw else []

        detections.append(OcrDetectionResult(
            text=text,
            confidence=round(confidence, 4),
            bbox=bbox,
        ))

    # Apply confidence filter
    if min_confidence > 0:
        before = len(detections)
        filtered = [d for d in detections if d.confidence >= min_confidence]
        dropped = before - len(filtered)
        if dropped > 0:
            logger.debug("Confidence filter: dropped %d/%d detections below %.2f",
                         dropped, before, min_confidence)
        # Don't filter everything — fallback to original
        if filtered:
            detections = filtered

    raw_text = "\n".join(d.text for d in detections)
    return OcrEngineResult(detections=detections, raw_text=raw_text)


def _run_ocr(image: np.ndarray, det_db_thresh: float | None = None) -> list | None:
    """Execute PaddleOCR on image."""
    try:
        ocr = _get_ocr()

        # If a custom threshold is needed, we adjust temporarily
        if det_db_thresh is not None:
            try:
                from paddleocr import PaddleOCR
                temp_ocr = PaddleOCR(
                    use_angle_cls=True,
                    lang='es',
                    show_log=False,
                    use_gpu=False,
                    det_db_thresh=det_db_thresh,
                    rec_batch_num=6,
                    enable_mkldnn=False,
                )
                return temp_ocr.ocr(image, cls=True)
            except Exception:
                pass

        return ocr.ocr(image, cls=True)
    except Exception as e:
        logger.warning("PaddleOCR failed: %s", e)
        return None


def is_available() -> bool:
    """Check if PaddleOCR can be loaded."""
    try:
        _get_ocr()
        return True
    except Exception:
        return False
