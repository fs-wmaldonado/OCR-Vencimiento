"""
Tests for the Python OCR service.
"""

import pytest
from services.label_parser import (
    parse,
    normalize_text,
    normalise_date,
    normalise_date_str,
    find_alpha_lote,
    find_date_or_year,
    collect_all_dates,
    ParsedFields,
)


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Normalization tests
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

class TestNormalization:
    def test_oslash_to_zero(self):
        assert "0" in normalize_text("\u00f8")
        assert "0" in normalize_text("\u00d8")

    def test_bullet_to_dot(self):
        assert "." in normalize_text("\u2022")

    def test_semicolon_to_colon(self):
        result = normalize_text("v;")
        assert "v:" in result

    def test_u_to_v(self):
        result = normalize_text("u: 06/2028")
        assert result.startswith("V:")

    def test_garbled_year(self):
        result = normalize_text("20? 7")
        assert "2027" in result

    def test_keyword_stuck_to_date(self):
        result = normalize_text("CAD.06/2028")
        assert "CAD:" in result or "CAD: " in result

    def test_double_separator(self):
        result = normalize_text("FAB::")
        assert "::" not in result

    def test_dot_as_separator(self):
        result = normalize_text("03.2025")
        assert "03/2025" in result

    def test_backslash_to_slash(self):
        result = normalize_text("06\\2028")
        assert "06/2028" in result

    def test_pipe_to_slash(self):
        result = normalize_text("06|2028")
        assert "06/2028" in result


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Date helper tests
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

class TestDateHelper:
    def test_standard_date(self):
        assert normalise_date("06", "2028") == "06/2028"

    def test_two_digit_year(self):
        assert normalise_date("12", "25") == "12/2025"

    def test_invalid_month(self):
        assert normalise_date("13", "2025") is None
        assert normalise_date("0", "2025") is None

    def test_date_str_standard(self):
        assert normalise_date_str("06/2028") == "06/2028"

    def test_date_str_reverse(self):
        assert normalise_date_str("2028/06") == "06/2028"

    def test_date_str_dash(self):
        assert normalise_date_str("12-25") == "12/2025"

    def test_find_date_or_year_date(self):
        assert find_date_or_year("06/2028") == "06/2028"

    def test_find_date_or_year_standalone(self):
        assert find_date_or_year("2028") == "2028"

    def test_collect_all_dates(self):
        dates = collect_all_dates("FAB: 01/2024  VENC: 06/2028")
        assert len(dates) == 2
        assert dates[0][0] == "01/2024"
        assert dates[1][0] == "06/2028"


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Lote helper tests
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

class TestLoteHelper:
    def test_numeric_lote(self):
        result = find_alpha_lote("317581")
        assert result == "317581"

    def test_alpha_lote(self):
        result = find_alpha_lote("24A30")
        assert result == "24A30"

    def test_false_positive(self):
        result = find_alpha_lote("Tel 123456")
        assert result is None


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Parser integration tests
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

class TestParser:
    def test_empty_text(self):
        result = parse("")
        assert not result.has_any

    def test_prefix_format(self):
        text = "LOTE: 317581\nFAB: 01/2024\nVENC: 06/2028"
        result = parse(text)
        assert result.lote == "317581"
        assert result.fabricacion == "01/2024"
        assert result.vencimiento == "06/2028"

    def test_column_format(self):
        text = "LOTE    FAB    VENC\n317581  01/2024 06/2028"
        result = parse(text)
        assert result.lote is not None
        assert result.vencimiento is not None

    def test_keyword_stuck_to_date(self):
        text = "VENC06/2028\nLOTE 12345"
        result = parse(text)
        assert result.vencimiento == "06/2028"
        assert result.lote is not None

    def test_reverse_date(self):
        text = "VENC: 2028/06\nLOTE: AB1234"
        result = parse(text)
        assert result.vencimiento == "06/2028"

    def test_chronology_correction(self):
        # venc < fab should be corrected
        text = "FAB: 06/2028\nVENC: 01/2024"
        result = parse(text)
        assert result.fabricacion == "01/2024"
        assert result.vencimiento == "06/2028"

    def test_individual_field(self):
        text = "algo FAB algo 01/2024 algo VENC algo 06/2028 LOT 12345"
        result = parse(text)
        assert result.fabricacion == "01/2024"
        assert result.vencimiento == "06/2028"

    def test_crossline(self):
        text = "LOTE\n\n317581\nVENC\n06/2028"
        result = parse(text)
        assert result.lote == "317581"
        assert result.vencimiento == "06/2028"

    def test_date_heuristic_single_date(self):
        text = "LOTE: 12345\n06/2028"
        result = parse(text)
        assert result.lote is not None
        assert result.vencimiento is not None

    def test_complete_fields(self):
        text = "LOTE: 317581 FAB: 01/2024 VENC: 06/2028"
        result = parse(text)
        assert result.is_complete


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Preprocessor tests (basic, no image needed)
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

class TestPreprocessor:
    def test_generate_variants_black_image(self):
        """Test that black image generates some variants."""
        import cv2
        import numpy as np
        # Create a simple 100x100 black image as JPEG bytes
        img = np.zeros((100, 100, 3), dtype=np.uint8)
        _, buf = cv2.imencode('.jpg', img)
        image_bytes = buf.tobytes()

        from services.preprocessor import generate_variants
        variants = generate_variants(image_bytes)
        assert len(variants) >= 1
        assert variants[0].name == "original"

    def test_generate_variants_invalid(self):
        from services.preprocessor import generate_variants
        variants = generate_variants(b"not an image")
        # Should return empty or at least not crash
        assert isinstance(variants, list)


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# FastAPI endpoint tests
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

class TestEndpoints:
    @pytest.fixture
    def client(self):
        from fastapi.testclient import TestClient
        from main import app
        return TestClient(app)

    def test_health(self, client):
        response = client.get("/health")
        assert response.status_code == 200
        data = response.json()
        assert data["status"] in ("ok", "degraded")
        assert data["engine"] == "PaddleOCR"

    def test_process_empty_file(self, client):
        from io import BytesIO
        response = client.post(
            "/process",
            files={"file": ("test.jpg", BytesIO(b""), "image/jpeg")},
        )
        assert response.status_code == 400

    def test_process_with_image(self, client):
        """Test with a valid but blank image."""
        import cv2
        import numpy as np
        img = np.ones((200, 400, 3), dtype=np.uint8) * 255
        # Add some text-like patterns
        cv2.putText(img, "LOTE: 12345", (10, 50), cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 0, 0), 2)
        cv2.putText(img, "VENC: 06/2028", (10, 100), cv2.FONT_HERSHEY_SIMPLEX, 0.8, (0, 0, 0), 2)
        _, buf = cv2.imencode('.jpg', img)

        from io import BytesIO
        response = client.post(
            "/process",
            files={"file": ("test.jpg", BytesIO(buf.tobytes()), "image/jpeg")},
        )
        assert response.status_code == 200
        data = response.json()
        assert "raw_text" in data
        assert "confidence" in data
        assert "elapsed_seconds" in data

    def test_barcode_endpoint(self, client):
        """Test barcode endpoint with a blank image."""
        import cv2
        import numpy as np
        img = np.ones((100, 100, 3), dtype=np.uint8) * 255
        _, buf = cv2.imencode('.jpg', img)

        from io import BytesIO
        response = client.post(
            "/barcode",
            files={"file": ("test.jpg", BytesIO(buf.tobytes()), "image/jpeg")},
        )
        assert response.status_code == 200
        assert isinstance(response.json(), list)

    def test_preprocess_endpoint(self, client):
        """Test preprocess endpoint returns an image."""
        import cv2
        import numpy as np
        img = np.ones((100, 100, 3), dtype=np.uint8) * 128
        _, buf = cv2.imencode('.jpg', img)

        from io import BytesIO
        response = client.post(
            "/preprocess",
            files={"file": ("test.jpg", BytesIO(buf.tobytes()), "image/jpeg")},
        )
        assert response.status_code == 200
        assert response.headers["content-type"] == "image/jpeg"
