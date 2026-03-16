"""
Label parser — ports the .NET parsing pipeline to Python.

Strategies (in priority order):
1. ColumnFormat — header line with 2+ keywords, values below
2. FragmentedColumn — keywords on consecutive lines, values follow
3. PrefixFormat — "KEYWORD: value" on same line
4. CrosslineFormat — keyword on one line, value on nearby line (±4)
5. IndividualField — loose fallback across entire text

After strategies, applies:
- Chronological validation / correction
- Date heuristic for missing dates
"""

from __future__ import annotations

import re
import logging
from dataclasses import dataclass

logger = logging.getLogger(__name__)


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Data classes
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

@dataclass
class ParsedFields:
    lote: str | None = None
    fabricacion: str | None = None
    vencimiento: str | None = None

    @property
    def is_complete(self) -> bool:
        return all([self.lote, self.fabricacion, self.vencimiento])

    @property
    def has_any(self) -> bool:
        return any([self.lote, self.fabricacion, self.vencimiento])

    def merge_with(self, other: ParsedFields) -> None:
        """Merge non-null fields from `other` into self."""
        if other.lote and not self.lote:
            self.lote = other.lote
        if other.fabricacion and not self.fabricacion:
            self.fabricacion = other.fabricacion
        if other.vencimiento and not self.vencimiento:
            self.vencimiento = other.vencimiento


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Date helper
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

DATE_PATTERN = r'(\d{1,2})\s*[/\-.]\s*(\d{2,4})'
REVERSE_DATE_PATTERN = r'(20\d{2})\s*[/\-.]\s*(\d{1,2})'

_date_re = re.compile(DATE_PATTERN)
_reverse_date_re = re.compile(REVERSE_DATE_PATTERN)


def normalise_date(month_str: str, year_str: str) -> str | None:
    """Normalise month/year into MM/YYYY. Returns None if invalid."""
    month = month_str.zfill(2)
    try:
        month_int = int(month)
    except ValueError:
        return None
    if month_int < 1 or month_int > 12:
        return None

    year = year_str
    if len(year) == 2:
        y = int(year)
        year = ("20" if y < 50 else "19") + year
    elif len(year) == 3:
        year += "0"

    try:
        year_int = int(year)
    except ValueError:
        return None
    if year_int < 1990 or year_int > 2099:
        return None

    return f"{month}/{year}"


def normalise_date_str(raw: str) -> str | None:
    """Extract and normalise a date from raw text."""
    # YYYY/MM reverse
    m = _reverse_date_re.search(raw)
    if m:
        d = normalise_date(m.group(2), m.group(1))
        if d:
            return d

    # Standard MM/YYYY
    m = _date_re.search(raw)
    if m:
        return normalise_date(m.group(1), m.group(2))

    # Embedded: "0172027" → "01/2027"
    m = re.search(r'(?<!\d)(\d{2})\d?(20[0-3]\d)(?!\d)', raw)
    if m:
        return normalise_date(m.group(1), m.group(2))

    return None


def find_date_or_year(text: str) -> str | None:
    """Find a date or standalone year."""
    d = normalise_date_str(text)
    if d:
        return d

    # "2027 04" or "2028 06"
    m = re.search(r'\b(20\d{2})\s+(\d{1,2})\b', text)
    if m:
        fd = normalise_date(m.group(2), m.group(1))
        if fd:
            return fd

    y = find_standalone_year(text)
    if y:
        return y

    # Embedded: "0882025" → "08/2025"
    m = re.search(r'(\d{2})(20[2-3]\d)', text)
    if m:
        month = int(m.group(1))
        if 1 <= month <= 12:
            return f"{m.group(1)}/{m.group(2)}"

    return None


def find_standalone_year(text: str) -> str | None:
    m = re.search(r'\b(20\d{2})\b', text)
    if m:
        return m.group(1)
    m = re.search(r'(20[2-3]\d)(?:\D|$)', text)
    return m.group(1) if m else None


def date_to_sortable(date_str: str | None) -> int | None:
    if not date_str:
        return None
    parts = date_str.split('/')
    if len(parts) == 2:
        try:
            return int(parts[1]) * 100 + int(parts[0])
        except ValueError:
            return None
    if len(parts) == 1 and len(date_str) == 4:
        try:
            return int(date_str) * 100
        except ValueError:
            return None
    return None


def collect_all_dates(text: str) -> list[tuple[str, int]]:
    """Collect all dates sorted ascending by sortable value."""
    dates: list[tuple[str, int]] = []
    seen: set[int] = set()

    for m in _date_re.finditer(text):
        norm = normalise_date(m.group(1), m.group(2))
        if not norm:
            continue
        s = date_to_sortable(norm)
        if s and s not in seen:
            dates.append((norm, s))
            seen.add(s)

    for m in _reverse_date_re.finditer(text):
        norm = normalise_date(m.group(2), m.group(1))
        if not norm:
            continue
        s = date_to_sortable(norm)
        if s and s not in seen:
            dates.append((norm, s))
            seen.add(s)

    dates.sort(key=lambda x: x[1])
    return dates


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Text helpers
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

def get_non_empty_lines(text: str) -> list[str]:
    return [line.strip() for line in text.split('\n') if line.strip()]


def flatten(text: str) -> str:
    return ' '.join(text.split('\n'))


_fab_kw = re.compile(r'\bFAB(?:RICACI[O0ÓO]N)?\.?\b|\bFR[EB]\.?\b|\bMFG\b', re.IGNORECASE)
_lote_kw = re.compile(r'\b(?:LOTE?|LOT|BATCH)\b', re.IGNORECASE)
_vence_kw = re.compile(r'\b(?:VENC(?:IMIENTO|E)?|CAD(?:UC(?:IDAD|A)?)?|EXP(?:IRY|IRATION)?)\b\.?', re.IGNORECASE)


def classify_line(line: str) -> str | None:
    stripped = line.strip()
    if not stripped:
        return None
    for regex, key in [(_fab_kw, 'fab'), (_lote_kw, 'lote'), (_vence_kw, 'vence')]:
        m = regex.search(stripped)
        if not m:
            continue
        clean = regex.sub('', stripped.upper()).strip(' :=.-')
        if len(clean) <= 5:
            return key
    return None


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Lote helpers
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

_false_positive_re = re.compile(
    r'\b(?:Postal|Apdo|Reg\.?|PBX|Tel[eé]?f?|R\.S\.|www\.|http|Hecho\s+en)', re.IGNORECASE
)


def is_false_positive_context(text: str) -> bool:
    return bool(_false_positive_re.search(text))


def find_lote(text: str) -> str | None:
    if is_false_positive_context(text):
        return None
    m = re.search(r'\d{3,}', text)
    if m:
        return m.group()
    cleaned = re.sub(r'(\d)\s+(\d)', r'\1\2', text)
    m = re.search(r'\d{3,}', cleaned)
    return m.group() if m else None


def find_alpha_lote(text: str) -> str | None:
    if is_false_positive_context(text):
        return None
    cleaned = text.strip().lstrip('# ')
    for m in re.finditer(r'\b([A-Za-z0-9][A-Za-z0-9\-]*[A-Za-z0-9])\b', cleaned):
        val = m.group()
        if (len(val) >= 3 and re.search(r'\d', val)
                and normalise_date_str(val) is None
                and not _lote_kw.search(val)
                and not _fab_kw.search(val)
                and not _vence_kw.search(val)):
            return val
    return find_lote(text)


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# OCR Text Normalizer  (13 rules — mirrors .NET OcrTextNormalizer)
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

def _ocr_digit_fix(text: str) -> str:
    mapping = {
        'O': '0', 'o': '0',
        'z': '2', 'Z': '2',
        'I': '1', 'l': '1',
        'S': '5', 's': '5',
        'B': '8',
        'G': '6', 'g': '6',
        'T': '7',
        'q': '9',
    }
    return ''.join(mapping.get(c, c) for c in text)


def _fix_ocr_digits_in_dates(text: str) -> str:
    def _replacer(m):
        left = _ocr_digit_fix(m.group(1))
        sep = m.group(2)
        right = _ocr_digit_fix(m.group(3))
        candidate = f"{left}{sep}{right}"
        if (re.match(r'^\d{1,2}[/\-]\d{2,4}$', candidate)
                or re.match(r'^\d{4}[/\-]\d{1,2}$', candidate)):
            return candidate
        return m.group(0)
    return re.sub(
        r'(?<![A-Za-z])([A-Za-z0-9]{1,2})\s*([/\-])\s*([A-Za-z0-9]{2,5})(?![A-Za-z0-9])',
        _replacer, text
    )


def _fix_spaced_dates(text: str) -> str:
    def _replacer(m):
        left = m.group(1) + m.group(2)
        right = m.group(3) + m.group(4)
        if m.group(5):
            right += m.group(5) + m.group(6)
        if m.group(7):
            right += m.group(7) + m.group(8)
        return f"{left}/{right}"
    return re.sub(
        r'(\d)\s+(\d)\s*[/\-]\s*(\d)\s+(\d)(?:\s+(\d)\s+(\d))?(?:\s+(\d)\s+(\d))?',
        _replacer, text
    )


def normalize_text(raw_text: str) -> str:
    """Apply 13 normalisation rules matching the .NET OcrTextNormalizer."""
    if not raw_text or not raw_text.strip():
        return raw_text

    text = raw_text

    # 1. ø/Ø → 0
    text = text.replace('\u00f8', '0').replace('\u00d8', '0')

    # 2. • → .
    text = text.replace('\u2022', '.').replace('\u2023', '.')

    # 3. ¿ → remove
    text = text.replace('\u00bf', '')

    # 4. Line-start letter + semicolon → colon
    text = re.sub(r'(?m)^([A-Za-z])\s*;', r'\1:', text)

    # 5. u:/U: at line start → V:
    text = re.sub(r'(?m)^[uU]\s*:', 'V:', text)

    # 6. Fix OCR digit confusion in date-like patterns
    text = _fix_ocr_digits_in_dates(text)

    # 7. Fix garbled years: "20? 7" → "2027"
    text = re.sub(r'20\s*\?\s*(\d)', r'202\1', text)

    # 8. Keywords stuck to dates: "CAD.06/2028" → "CAD: 06/2028"
    text = re.sub(
        r'(LOT[E]?|FAB|MFG|EXP|VENC|CAD(?:UC)?|BATCH|V|F|L)\.?(\d{2}[/\-.])',
        r'\1: \2', text, flags=re.IGNORECASE
    )

    # 9. Double separators: "FAB::" → "FAB:"
    text = re.sub(r'([:;])\s*\1+', r'\1', text)

    # 10. Spaces inside dates
    text = _fix_spaced_dates(text)

    # 11. Dot as date separator
    def _dot_separator(m):
        left = int(m.group(1))
        right = m.group(2)
        if 1 <= left <= 12 and len(right) in (2, 4):
            return f"{m.group(1)}/{right}"
        return m.group(0)
    text = re.sub(r'(?<!\d)(\d{1,2})\.(\d{2,4})(?!\d)', _dot_separator, text)

    # 12. A → 0 in numeric date context
    text = re.sub(r'(?<![A-Za-z])A(\d[/\-]\d{2,4})', r'0\1', text, flags=re.IGNORECASE)

    # 13. Backslash/pipe → slash
    text = text.replace('\\', '/').replace('|', '/')

    return text


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Parsing strategies
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

def _strategy_column_format(normalized: str) -> ParsedFields | None:
    """Strategy 1 — Column header + value row."""
    lines = get_non_empty_lines(normalized)
    for idx in range(len(lines)):
        upper = lines[idx].upper()
        has_fab = bool(re.search(r'\bFAB', upper))
        has_lote = bool(re.search(r'\bLOTE?\b', upper))
        has_vence = bool(re.search(r'\bVENC', upper))

        count = sum([has_fab, has_lote, has_vence])
        if count < 2 or idx + 1 >= len(lines):
            continue

        val_line = lines[idx + 1]
        positions: list[tuple[int, str]] = []

        for pattern, key in [(r'\bFAB', 'fab'), (r'\bLOTE?\b', 'lote'), (r'\bVENC', 'vence')]:
            m = re.search(pattern, upper)
            if m:
                positions.append((m.start(), key))
        positions.sort(key=lambda x: x[0])

        tokens = val_line.split()
        lote = fab = venc = None

        for i in range(min(len(positions), len(tokens))):
            tok = tokens[i]
            key = positions[i][1]
            if key == 'lote':
                lote = find_alpha_lote(tok)
            elif key == 'fab':
                fab = normalise_date_str(tok)
            elif key == 'vence':
                venc = normalise_date_str(tok)

        return ParsedFields(lote, fab, venc)
    return None


def _strategy_fragmented_column(normalized: str) -> ParsedFields | None:
    """Strategy 2 — Keywords on consecutive lines, values after."""
    lines = get_non_empty_lines(normalized)
    if len(lines) < 4:
        return None

    classifications = [classify_line(l) for l in lines]

    for start in range(len(lines) - 1):
        if classifications[start] is None:
            continue

        kw_sequence: list[tuple[int, str]] = []
        j = start
        while j < len(lines) and classifications[j] is not None:
            kw_sequence.append((j, classifications[j]))
            j += 1
        if len(kw_sequence) < 2:
            continue

        value_start = j
        values: list[str] = []
        for k in range(value_start, min(value_start + len(kw_sequence) + 2, len(lines))):
            values.append(lines[k])

        lote = fab = venc = None
        found = False

        for vi in range(min(len(kw_sequence), len(values))):
            val = values[vi]
            kw_type = kw_sequence[vi][1]
            if kw_type == 'lote':
                lot = find_alpha_lote(val)
                if lot:
                    lote = lot
                    found = True
            elif kw_type == 'fab':
                d = normalise_date_str(val)
                if d:
                    fab = d
                    found = True
            elif kw_type == 'vence':
                d = normalise_date_str(val)
                if d:
                    venc = d
                    found = True

        if found:
            return ParsedFields(lote, fab, venc)
    return None


_KW_LOTE = r'\b(?:LOTE|LOT|BATCH|L)\b'
_KW_FAB = r'\b(?:FABRICACION|FAB(?:RICACI[O0]N)?|MFG|MANUFACTUR[AE]?|FRE|FRB|F)\b\.?'
_KW_VENC = r'\b(?:VENCIMIENTO|VENCE|VENC|CAD(?:UC(?:IDAD|A)?)?|EXP(?:IRY|IRATION)?|V)\b\.?'


def _strategy_prefix_format(normalized: str) -> ParsedFields | None:
    """Strategy 3 — 'KEYWORD: value' on the same line."""
    flat = flatten(normalized).upper()
    lote = fab = venc = None
    found = False

    # Lote
    m = re.search(_KW_LOTE + r'\s*[:=.\-]?\s*#?\s*([A-Z0-9][A-Z0-9\-]*[A-Z0-9]|[A-Z0-9]{3,})', flat)
    if m and re.search(r'\d', m.group(1)) and not is_false_positive_context(m.group(0)):
        lote = m.group(1)
        found = True

    # Fab
    m = re.search(_KW_FAB + r'\s*[:=.\-]?\s*' + DATE_PATTERN, flat)
    if m:
        d = normalise_date(m.group(1), m.group(2))
        if d:
            fab = d
            found = True

    # Venc
    m = re.search(_KW_VENC + r'\s*[:=.\-]?\s*' + DATE_PATTERN, flat)
    if m:
        d = normalise_date(m.group(1), m.group(2))
        if d:
            venc = d
            found = True

    # M: prefix for fab
    if not fab:
        m = re.search(r'\bM\s*[:=.]\s*' + DATE_PATTERN, flat)
        if m:
            d = normalise_date(m.group(1), m.group(2))
            if d:
                fab = d
                found = True

    # E: prefix for venc
    if not venc:
        m = re.search(r'\bE\s*[:=.]\s*' + DATE_PATTERN, flat)
        if m:
            d = normalise_date(m.group(1), m.group(2))
            if d:
                venc = d
                found = True

    # YYYY/MM reverse for fab
    if not fab:
        m = re.search(_KW_FAB + r'\s*[:=.\-]?\s*' + REVERSE_DATE_PATTERN, flat)
        if m:
            d = normalise_date(m.group(2), m.group(1))
            if d:
                fab = d
                found = True

    # YYYY/MM reverse for venc
    if not venc:
        m = re.search(_KW_VENC + r'\s*[:=.\-]?\s*' + REVERSE_DATE_PATTERN, flat)
        if m:
            d = normalise_date(m.group(2), m.group(1))
            if d:
                venc = d
                found = True

    return ParsedFields(lote, fab, venc) if found else None


def _strategy_crossline_format(normalized: str) -> ParsedFields | None:
    """Strategy 4 — Keyword on one line, value on nearby line (±4)."""
    lines = get_non_empty_lines(normalized)
    lote = fab = venc = None
    found = False
    look_range = 4

    for i in range(len(lines)):
        upper = lines[i].upper()

        # Lote keyword
        if re.search(r'\b(?:LOTE?|LOT|BATCH)', upper) and find_alpha_lote(lines[i]) is None:
            for j in range(i + 1, min(i + look_range + 1, len(lines))):
                lot = find_alpha_lote(lines[j])
                if lot and not lote:
                    lote = lot
                    found = True
                    break
            if not lote:
                for j in range(i - 1, max(i - look_range - 1, -1), -1):
                    lot = find_alpha_lote(lines[j])
                    if lot:
                        lote = lot
                        found = True
                        break

        # Fabricación keyword
        if re.search(r'\b(?:FAB|MFG|MANUFACTUR|FR[EB])', upper) and normalise_date_str(lines[i]) is None:
            for j in range(i + 1, min(i + look_range + 1, len(lines))):
                d = normalise_date_str(lines[j])
                if d and not fab:
                    fab = d
                    found = True
                    break
            if not fab:
                for j in range(i - 1, max(i - look_range - 1, -1), -1):
                    d = normalise_date_str(lines[j])
                    if d:
                        fab = d
                        found = True
                        break

        # Vencimiento keyword
        if re.search(r'\b(?:VENC|CAD(?:UC)?|EXP(?:IR)?)', upper) and normalise_date_str(lines[i]) is None:
            for j in range(i + 1, min(i + look_range + 1, len(lines))):
                d = find_date_or_year(lines[j])
                if d and not venc:
                    venc = d
                    found = True
                    break
            if not venc:
                for j in range(i - 1, max(i - look_range - 1, -1), -1):
                    d = find_date_or_year(lines[j])
                    if d:
                        venc = d
                        found = True
                        break

    return ParsedFields(lote, fab, venc) if found else None


def _strategy_individual_field(normalized: str) -> ParsedFields | None:
    """Strategy 5 — Loose fallback across flattened text."""
    flat = flatten(normalized).upper()
    lote = fab = venc = None

    m = re.search(r'(?:LOTE?|LOT|BATCH)\s*[^A-Z0-9]{0,5}([A-Z0-9\-]{3,})', flat)
    if m and re.search(r'\d', m.group(1)) and not is_false_positive_context(m.group(0)):
        lote = m.group(1)

    m = re.search(r'(?:FAB|MFG|MANUFACTUR|FR[EB])[^0-9]{0,15}' + DATE_PATTERN, flat)
    if m:
        d = normalise_date(m.group(1), m.group(2))
        if d:
            fab = d

    m = re.search(r'(?:VENC|CAD(?:UC)?|EXP(?:IR)?)[^0-9]{0,15}' + DATE_PATTERN, flat)
    if m:
        d = normalise_date(m.group(1), m.group(2))
        if d:
            venc = d

    result = ParsedFields(lote, fab, venc)
    return result if result.has_any else None


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Chronology validation
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

def _apply_date_heuristic(text: str, fields: ParsedFields) -> ParsedFields:
    """Fill missing dates using earliest/latest heuristic."""
    if fields.fabricacion and fields.vencimiento:
        return fields

    dates = collect_all_dates(text)
    if not dates:
        return fields

    unique = list({s: n for n, s in dates}.items())  # sortable → normalised
    unique.sort(key=lambda x: x[0])

    fab = fields.fabricacion
    venc = fields.vencimiento

    if len(unique) >= 2:
        if not fab:
            fab = unique[0][1]
        if not venc:
            venc = unique[-1][1]
    elif len(unique) == 1:
        date_str = unique[0][1]
        if venc is None and fab is None:
            venc = date_str
        elif venc is None and fab != date_str:
            venc = date_str
        elif fab is None and venc != date_str:
            fab = date_str

    return ParsedFields(fields.lote, fab, venc)


def _validate_chronology(text: str, fields: ParsedFields) -> ParsedFields:
    """Validate/fix fab < venc ordering."""
    fab_s = date_to_sortable(fields.fabricacion)
    venc_s = date_to_sortable(fields.vencimiento)
    all_dates = collect_all_dates(text)
    unique = list({s: n for n, s in all_dates}.items())
    unique.sort(key=lambda x: x[0])

    # Same date → differentiate
    if fab_s and venc_s and fab_s == venc_s:
        if len(unique) >= 2:
            return ParsedFields(fields.lote, unique[0][1], unique[-1][1])
        return ParsedFields(fields.lote, None, fields.vencimiento)

    # venc < fab → fix
    if fab_s and venc_s and venc_s < fab_s:
        if len(unique) >= 2 and unique[-1][0] > unique[0][0]:
            return ParsedFields(fields.lote, unique[0][1], unique[-1][1])
        return ParsedFields(fields.lote, fields.vencimiento, fields.fabricacion)

    # Later date available
    if venc_s and unique and unique[-1][0] > venc_s:
        new_fab = fields.fabricacion or fields.vencimiento
        return ParsedFields(fields.lote, new_fab, unique[-1][1])

    return fields


# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━
# Main parser
# ━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━

# Ordered by priority
_STRATEGIES = [
    _strategy_column_format,
    _strategy_fragmented_column,
    _strategy_prefix_format,
    _strategy_crossline_format,
    _strategy_individual_field,
]


def parse(raw_text: str) -> ParsedFields:
    """
    Parse pharmaceutical label text to extract Lote, Fabricación, Vencimiento.

    Applies normalization → strategies cascade → chronology validation.
    """
    if not raw_text or not raw_text.strip():
        return ParsedFields()

    normalized = normalize_text(raw_text)
    fields = ParsedFields()

    for strategy in _STRATEGIES:
        result = strategy(normalized)
        if result is None:
            continue
        fields.merge_with(result)
        if fields.is_complete:
            break

    # Post-validation
    fields = _apply_date_heuristic(normalized, fields)
    fields = _validate_chronology(normalized, fields)

    return fields
