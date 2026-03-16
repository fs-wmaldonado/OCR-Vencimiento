"""
OpenCV preprocessing pipeline for pharmaceutical label images.

Pipeline:
1. Resize (upscale if needed)
2. Deskew (auto angle detection with Hough lines)
3. CLAHE (Contrast Limited Adaptive Histogram Equalization)
4. Denoising (fastNlMeansDenoising)
5. Sharpening (unsharp mask)
6. Adaptive binarization
"""

from __future__ import annotations

import logging
from dataclasses import dataclass

import cv2
import numpy as np

logger = logging.getLogger(__name__)

TARGET_WIDTH = 1600


@dataclass
class PreprocessResult:
    """A named image variant."""
    name: str
    image: np.ndarray  # BGR or grayscale


def generate_variants(image_bytes: bytes) -> list[PreprocessResult]:
    """Generate multiple preprocessed variants of an image for OCR."""
    variants: list[PreprocessResult] = []

    try:
        # Decode image
        nparr = np.frombuffer(image_bytes, np.uint8)
        img = cv2.imdecode(nparr, cv2.IMREAD_COLOR)
        if img is None:
            logger.warning("Failed to decode image")
            return variants

        # 0. Original (resized)
        resized = _resize_if_needed(img)
        variants.append(PreprocessResult("original", resized))

        # 1. Deskewed
        deskewed = _deskew(resized)
        if deskewed is not None:
            variants.append(PreprocessResult("deskewed", deskewed))
            base = deskewed
        else:
            base = resized

        # 2. CLAHE on grayscale
        gray = cv2.cvtColor(base, cv2.COLOR_BGR2GRAY)
        clahe_img = _apply_clahe(gray)
        variants.append(PreprocessResult("clahe", cv2.cvtColor(clahe_img, cv2.COLOR_GRAY2BGR)))

        # 3. Denoised + sharpened
        denoised = _denoise(gray)
        sharpened = _sharpen(denoised)
        variants.append(PreprocessResult("denoise_sharpen", cv2.cvtColor(sharpened, cv2.COLOR_GRAY2BGR)))

        # 4. CLAHE + denoise + sharpen (full pipeline)
        full = _sharpen(_denoise(clahe_img))
        variants.append(PreprocessResult("clahe_denoise_sharpen", cv2.cvtColor(full, cv2.COLOR_GRAY2BGR)))

        # 5. Adaptive binarization
        binarized = _adaptive_binarize(clahe_img)
        variants.append(PreprocessResult("adaptive_binarize", cv2.cvtColor(binarized, cv2.COLOR_GRAY2BGR)))

        # 6. Otsu binarization
        otsu = _otsu_binarize(gray)
        variants.append(PreprocessResult("otsu_binarize", cv2.cvtColor(otsu, cv2.COLOR_GRAY2BGR)))

        # 7. High contrast
        high_contrast = _high_contrast(gray)
        variants.append(PreprocessResult("high_contrast", cv2.cvtColor(high_contrast, cv2.COLOR_GRAY2BGR)))

        logger.debug("Generated %d image variants", len(variants))

    except Exception as e:
        logger.warning("Error generating variants: %s", e)
        if not variants:
            # Fallback: try to at least return the original
            nparr = np.frombuffer(image_bytes, np.uint8)
            img = cv2.imdecode(nparr, cv2.IMREAD_COLOR)
            if img is not None:
                variants.append(PreprocessResult("original", img))

    return variants


def preprocess_full_pipeline(image_bytes: bytes) -> tuple[np.ndarray, list[str]]:
    """
    Run the full preprocessing pipeline and return the best single image.
    Returns (processed_image, list_of_steps_applied).
    """
    steps: list[str] = []

    nparr = np.frombuffer(image_bytes, np.uint8)
    img = cv2.imdecode(nparr, cv2.IMREAD_COLOR)
    if img is None:
        raise ValueError("Failed to decode image")

    # 1. Resize
    img = _resize_if_needed(img)
    steps.append("resize")

    # 2. Deskew
    deskewed = _deskew(img)
    if deskewed is not None:
        img = deskewed
        steps.append("deskew")

    # 3. Convert to grayscale
    gray = cv2.cvtColor(img, cv2.COLOR_BGR2GRAY)

    # 4. CLAHE
    gray = _apply_clahe(gray)
    steps.append("clahe")

    # 5. Denoise
    gray = _denoise(gray)
    steps.append("denoise")

    # 6. Sharpen
    gray = _sharpen(gray)
    steps.append("sharpen")

    # Convert back to BGR for consistency
    result = cv2.cvtColor(gray, cv2.COLOR_GRAY2BGR)
    return result, steps


# ── Internal helpers ──────────────────────────────────────────


def _resize_if_needed(img: np.ndarray) -> np.ndarray:
    """Upscale to TARGET_WIDTH if image is smaller."""
    h, w = img.shape[:2]
    if w < TARGET_WIDTH:
        scale = TARGET_WIDTH / w
        new_w = int(w * scale)
        new_h = int(h * scale)
        return cv2.resize(img, (new_w, new_h), interpolation=cv2.INTER_CUBIC)
    return img


def _deskew(img: np.ndarray) -> np.ndarray | None:
    """
    Detect skew angle using Hough lines and correct it.
    Returns None if no significant skew detected.
    """
    try:
        gray = cv2.cvtColor(img, cv2.COLOR_BGR2GRAY)
        edges = cv2.Canny(gray, 50, 150, apertureSize=3)
        lines = cv2.HoughLinesP(
            edges, 1, np.pi / 180,
            threshold=100, minLineLength=100, maxLineGap=10
        )
        if lines is None or len(lines) < 3:
            return None

        # Compute angles of detected lines
        angles = []
        for line in lines:
            x1, y1, x2, y2 = line[0]
            if x2 - x1 == 0:
                continue
            angle = np.degrees(np.arctan2(y2 - y1, x2 - x1))
            # Only consider near-horizontal lines
            if abs(angle) < 30:
                angles.append(angle)

        if not angles:
            return None

        median_angle = float(np.median(angles))

        # Only deskew if angle is significant but not too extreme
        if abs(median_angle) < 0.5 or abs(median_angle) > 15:
            return None

        logger.debug("Deskew: detected angle %.2f°", median_angle)
        h, w = img.shape[:2]
        center = (w // 2, h // 2)
        rotation_matrix = cv2.getRotationMatrix2D(center, median_angle, 1.0)
        rotated = cv2.warpAffine(
            img, rotation_matrix, (w, h),
            flags=cv2.INTER_CUBIC,
            borderMode=cv2.BORDER_REPLICATE
        )
        return rotated

    except Exception as e:
        logger.debug("Deskew failed: %s", e)
        return None


def _apply_clahe(gray: np.ndarray, clip_limit: float = 2.0, tile_size: int = 8) -> np.ndarray:
    """Apply CLAHE (Contrast Limited Adaptive Histogram Equalization)."""
    clahe = cv2.createCLAHE(clipLimit=clip_limit, tileGridSize=(tile_size, tile_size))
    return clahe.apply(gray)


def _denoise(gray: np.ndarray, h: int = 10) -> np.ndarray:
    """Apply fast non-local means denoising."""
    return cv2.fastNlMeansDenoising(gray, None, h=h, templateWindowSize=7, searchWindowSize=21)


def _sharpen(gray: np.ndarray, sigma: float = 1.0, amount: float = 1.5) -> np.ndarray:
    """Apply unsharp mask sharpening."""
    blurred = cv2.GaussianBlur(gray, (0, 0), sigma)
    sharpened = cv2.addWeighted(gray, 1.0 + amount, blurred, -amount, 0)
    return sharpened


def _adaptive_binarize(gray: np.ndarray, block_size: int = 11, c: int = 2) -> np.ndarray:
    """Apply adaptive Gaussian threshold binarization."""
    return cv2.adaptiveThreshold(
        gray, 255, cv2.ADAPTIVE_THRESH_GAUSSIAN_C,
        cv2.THRESH_BINARY, block_size, c
    )


def _otsu_binarize(gray: np.ndarray) -> np.ndarray:
    """Apply Otsu's binarization."""
    _, binary = cv2.threshold(gray, 0, 255, cv2.THRESH_BINARY + cv2.THRESH_OTSU)
    return binary


def _high_contrast(gray: np.ndarray) -> np.ndarray:
    """High contrast grayscale: normalize + CLAHE with high clip."""
    normalized = cv2.normalize(gray, None, 0, 255, cv2.NORM_MINMAX)
    clahe = cv2.createCLAHE(clipLimit=4.0, tileGridSize=(4, 4))
    return clahe.apply(normalized)
