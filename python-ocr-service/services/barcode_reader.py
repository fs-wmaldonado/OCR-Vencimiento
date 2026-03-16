"""
Barcode detection using pyzbar with multi-rotation and multi-preprocessing.

Pipeline:
- For each rotation (0°, 90°, 180°, 270°):
    - For each variant (original, CLAHE, binarized):
        - Decode with pyzbar
        - If found → deduplicate and return (early exit)
"""

from __future__ import annotations

import logging
from dataclasses import dataclass

import cv2
import numpy as np

logger = logging.getLogger(__name__)

try:
    from pyzbar import pyzbar
    from pyzbar.pyzbar import ZBarSymbol
    PYZBAR_AVAILABLE = True
except ImportError:
    PYZBAR_AVAILABLE = False
    logger.warning("pyzbar not available — barcode detection disabled")


@dataclass
class BarcodeDetection:
    """A detected barcode."""
    format: str
    value: str
    confidence: float = 1.0


# Supported barcode types
SUPPORTED_TYPES = [
    ZBarSymbol.EAN13,
    ZBarSymbol.EAN8,
    ZBarSymbol.CODE128,
    ZBarSymbol.CODE39,
    ZBarSymbol.QRCODE,
    ZBarSymbol.DATABAR,
] if PYZBAR_AVAILABLE else []


def detect_barcodes(image_bytes: bytes) -> list[BarcodeDetection]:
    """
    Detect barcodes from image bytes with multi-rotation and multi-preprocessing.
    Returns deduplicated list of detected barcodes.
    """
    if not PYZBAR_AVAILABLE:
        return []

    nparr = np.frombuffer(image_bytes, np.uint8)
    img = cv2.imdecode(nparr, cv2.IMREAD_COLOR)
    if img is None:
        return []

    return detect_barcodes_from_array(img)


def detect_barcodes_from_array(img: np.ndarray) -> list[BarcodeDetection]:
    """
    Detect barcodes from a BGR numpy array with multi-rotation and multi-preprocessing.
    """
    if not PYZBAR_AVAILABLE:
        return []

    seen: set[str] = set()
    results: list[BarcodeDetection] = []

    rotations = [0, 90, 180, 270]

    for angle in rotations:
        rotated = _rotate(img, angle) if angle != 0 else img

        # Generate preprocessing variants
        variants = _generate_variants(rotated)

        for variant_name, variant_img in variants:
            decoded = _decode(variant_img)
            new_found = False

            for barcode in decoded:
                key = f"{barcode.format}:{barcode.value}"
                if key not in seen:
                    seen.add(key)
                    results.append(barcode)
                    new_found = True
                    logger.debug("Barcode found: %s=%s (rotation=%d°, variant=%s)",
                                 barcode.format, barcode.value, angle, variant_name)

            # Early exit if we found barcodes in this rotation
            if new_found and len(results) >= 1:
                logger.info("Barcode early exit: found %d barcodes at rotation=%d°", len(results), angle)
                # Continue checking other rotations for more barcodes
                break

    logger.info("Total barcodes detected: %d", len(results))
    return results


def _decode(img: np.ndarray) -> list[BarcodeDetection]:
    """Decode barcodes from a single image."""
    results: list[BarcodeDetection] = []
    try:
        decoded = pyzbar.decode(img, symbols=SUPPORTED_TYPES if SUPPORTED_TYPES else None)
        for d in decoded:
            try:
                value = d.data.decode('utf-8', errors='replace').strip()
                if not value:
                    continue

                fmt = d.type
                confidence = 1.0

                # Validate EAN checksums
                if fmt in ('EAN13', 'EAN8') and not _validate_ean(value):
                    confidence = 0.5

                results.append(BarcodeDetection(
                    format=fmt,
                    value=value,
                    confidence=confidence,
                ))
            except Exception:
                continue
    except Exception as e:
        logger.debug("pyzbar decode failed: %s", e)

    return results


def _generate_variants(img: np.ndarray) -> list[tuple[str, np.ndarray]]:
    """Generate preprocessing variants for barcode detection."""
    variants: list[tuple[str, np.ndarray]] = []

    # 1. Original
    gray = cv2.cvtColor(img, cv2.COLOR_BGR2GRAY) if len(img.shape) == 3 else img
    variants.append(("original", gray))

    # 2. CLAHE enhanced
    try:
        clahe = cv2.createCLAHE(clipLimit=2.0, tileGridSize=(8, 8))
        clahe_img = clahe.apply(gray)
        variants.append(("clahe", clahe_img))
    except Exception:
        pass

    # 3. Adaptive binarized
    try:
        binarized = cv2.adaptiveThreshold(
            gray, 255, cv2.ADAPTIVE_THRESH_GAUSSIAN_C,
            cv2.THRESH_BINARY, 11, 2
        )
        variants.append(("binarized", binarized))
    except Exception:
        pass

    return variants


def _rotate(img: np.ndarray, angle: int) -> np.ndarray:
    """Rotate image by 90, 180, or 270 degrees."""
    if angle == 90:
        return cv2.rotate(img, cv2.ROTATE_90_CLOCKWISE)
    elif angle == 180:
        return cv2.rotate(img, cv2.ROTATE_180)
    elif angle == 270:
        return cv2.rotate(img, cv2.ROTATE_90_COUNTERCLOCKWISE)
    return img


def _validate_ean(value: str) -> bool:
    """Validate EAN-13 or EAN-8 checksum."""
    if not value.isdigit():
        return False
    if len(value) not in (8, 13):
        return False

    digits = [int(d) for d in value]
    check = digits[-1]

    if len(value) == 13:
        total = sum(d * (1 if i % 2 == 0 else 3) for i, d in enumerate(digits[:-1]))
    else:  # EAN-8
        total = sum(d * (3 if i % 2 == 0 else 1) for i, d in enumerate(digits[:-1]))

    expected = (10 - (total % 10)) % 10
    return check == expected


def is_available() -> bool:
    """Check if pyzbar is available."""
    return PYZBAR_AVAILABLE
