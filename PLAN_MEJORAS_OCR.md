# Plan de Mejoras — OCR Vencimiento

> **Objetivo**: Automatizar la lectura de Lote, Fabricación y Vencimiento desde etiquetas de productos farmacéuticos, reemplazando la carga manual actual.
>
> **Contexto**: Una persona en el área de vencidos actualmente ingresa manualmente los datos de código de barras, lote, fabricación y vencimiento. La solución final será una estación con cámara donde el operador coloca el producto y captura la imagen.

---

## Estado Actual

### Arquitectura .NET (funcional)
```
OcrVencimiento.sln
├── Domain          → Modelos inmutables (ParsedFields, BarcodeResult, ValueObjects)
├── Application     → LabelParser orquestador + 5 estrategias + Helpers + Normalizer
├── Infrastructure  → 3 motores OCR + ZXing barcode + ImageSharp preprocessing
├── Api             → ASP.NET 9 REST API (POST /api/ocr/label, GET /api/ocr/engines)
└── Tests           → 91 tests (xUnit + FluentAssertions + NSubstitute)
```

### Motores OCR disponibles
| Motor | Tipo | Fortaleza | Debilidad |
|-------|------|-----------|-----------|
| Windows.Media.Ocr | WinRT nativo | Rápido, gratis | Solo Windows, texto limpio |
| Tesseract 5.2 | Open source | Bien documentado | Necesita buen contraste |
| PaddleOCR | Deep learning | Texto difícil, ángulos | Más lento, wrapper .NET inestable |

### Preprocesamiento actual (ImageSharp)
1. **original** — sin procesar
2. **upscale_sharpen** — escala a 1600px + Gaussian sharpen
3. **grayscale_contrast** — escala grises + contraste 1.5x
4. **invert** — escala grises invertida

### Problemas detectados con fotos reales (13 muestras)
| # | Problema | Impacto | Frecuencia |
|---|----------|---------|------------|
| 1 | Cada motor es mejor en fotos diferentes | Se pierde la mejor lectura | 80% fotos |
| 2 | Preprocesamiento sin CLAHE ni denoising | Texto con ruido/bajo contraste | 60% fotos |
| 3 | Sin corrección de ángulo (deskew) | Texto inclinado no se lee | 40% fotos |
| 4 | OCR confunde letras↔dígitos en fechas | Fechas garbled (`0A/2027`) | 30% fotos |
| 5 | Confianza baja no se filtra | Líneas basura contaminan el parsing | 25% fotos |
| 6 | Barcode con ZXing no rota imagen | Códigos en ángulo no se detectan | 50% fotos |
| 7 | Un solo motor por request | No hay consenso entre motores | 100% requests |

---

## OPCIÓN A — Mejorar .NET (Resultados inmediatos)

> **Tiempo estimado**: 1-2 días
> **Impacto esperado**: +20-30% precisión sobre el estado actual

### A.1 — Modo Ensemble (Multi-motor en paralelo)
**Archivo**: `OcrLabelService.cs`

**Qué hace**: En lugar de usar 1 solo motor, ejecutar los 3 en paralelo sobre cada variante y fusionar los mejores campos de cada uno.

**Lógica**:
```
Para cada variante de imagen:
  ├── WindowsOcr.RecognizeAsync(bytes)  ──┐
  ├── Tesseract.RecognizeAsync(bytes)    ──┼── Task.WhenAll (paralelo)
  └── PaddleOCR.RecognizeAsync(bytes)    ──┘
  
  Fusionar: para cada campo (Lote, Fab, Venc):
    → Tomar el valor del motor con mayor confianza
    → Si 2/3 motores coinciden, ese valor gana (votación)
```

**Cambios**:
- [ ] Nuevo `engine=ensemble` en `IOcrEngineResolver`
- [ ] Nuevo endpoint query param `?engine=ensemble` (default)
- [ ] `OcrLabelService.RunLabelOcrAsync` → modo ensemble cuando engine="ensemble"
- [ ] Fusión por votación mayoritaria + confianza
- [ ] Timeout por motor: 10s max, si un motor no responde se ignora

**Tiempo**: ~4 horas

---

### A.2 — Preprocesamiento mejorado (CLAHE + Denoise + Binarización)
**Archivo**: `ImageSharpPreprocessor.cs`

**Qué hace**: Agregar variantes de preprocesamiento más agresivas que mejoran el contraste adaptativo y eliminan ruido.

**Nuevas variantes**:
| # | Variante | Técnica | Mejora esperada |
|---|----------|---------|-----------------|
| 4 | `adaptive_threshold` | Binarización con umbral adaptativo | +15% texto bajo contraste |
| 5 | `denoise_sharpen` | Filtro mediana 3x3 + unsharp mask | +10% texto con ruido JPEG |
| 6 | `high_contrast_bw` | Grayscale + contraste 2.0x + binarización | +20% etiquetas oscuras |

**Nota**: ImageSharp no tiene CLAHE nativo. Se implementará contraste adaptativo por bloques manualmente o se usará binarización Otsu aproximada.

**Cambios**:
- [ ] 3 nuevas variantes en `ImageSharpPreprocessor`
- [ ] Método `ApplyAdaptiveThreshold` (umbral por bloques)
- [ ] Método `ApplyMedianDenoise` (filtro mediana Simple)
- [ ] Límite de variantes configurable vía `appsettings.json`

**Tiempo**: ~3 horas

---

### A.3 — Normalización OCR post-procesamiento mejorada
**Archivo**: `OcrTextNormalizer.cs`

**Qué hace**: Mejorar la corrección de errores OCR comunes antes del parsing.

**Nuevas reglas**:
```
Regla                        | Ejemplo              | Resultado
──────────────────────────── | ──────────────────── | ──────────
Keywords pegados a fecha     | CAD.06/2028          | CAD. 06/2028
Letra A en posición numérica | 0A/2027              | 04/2027
Doble punto/separadores      | FAB::01/2024         | FAB: 01/2024
Spaces en medio de fecha     | 0 1 / 2 0 2 4       | 01/2024
N como número                | LOT: N2345           | LOT: 12345 (solo si contexto numérico)
Punto como separador fecha   | 03.2025              | 03/2025
```

**Cambios**:
- [ ] 6 nuevas reglas de normalización en `OcrTextNormalizer`
- [ ] Tests para cada regla nueva
- [ ] No afecta reglas existentes (aditivo)

**Tiempo**: ~2 horas

---

### A.4 — Barcode multi-rotación
**Archivo**: `ZXingBarcodeReader.cs`

**Qué hace**: Intentar leer el código de barras en 4 rotaciones (0°, 90°, 180°, 270°) para capturar códigos girados.

**Cambios**:
- [ ] Rotación de imagen en 4 ángulos
- [ ] Intentar lectura en cada rotación
- [ ] Deduplicar resultados
- [ ] Timeout: 5s máximo total para las 4 rotaciones

**Tiempo**: ~1.5 horas

---

### A.5 — Filtrado por confianza
**Archivo**: `OcrLabelService.cs`

**Qué hace**: Antes de pasar el texto al parser, filtrar líneas OCR con confianza < 0.3 para reducir ruido.

**Cambios**:
- [ ] Método `FilterLowConfidenceDetections(OcrRawOutput, threshold)`
- [ ] `appsettings.json` → `"Ocr:MinConfidence": 0.3`
- [ ] Reconstruir `RawText` solo con líneas filtradas
- [ ] Log de líneas descartadas

**Tiempo**: ~1 hora

---

### A.6 — UI Web mejorada (3 modos de captura)
**Archivo**: `wwwroot/index.html`

**Qué hace**: UI moderna con 3 modos de entrada de imagen.

**Modos**:
1. **📁 Cargar imagen** — Input file clásico (actual)
2. **📷 Captura manual** — Abre cámara, muestra preview, botón "Capturar"
3. **🔄 Captura automática** — Cámara abierta, detecta estabilidad de imagen, captura automáticamente

**Diseño UI**:
```
┌──────────────────────────────────────────────────┐
│  🔬 OCR Vencimiento — Lector de Etiquetas       │
├──────────────────────────────────────────────────┤
│                                                  │
│  [📁 Cargar] [📷 Manual] [🔄 Auto]  Motor:[▼]  │
│                                                  │
│  ┌──────────────────────────────────────────┐    │
│  │                                          │    │
│  │         Cámara preview / Imagen          │    │
│  │                                          │    │
│  └──────────────────────────────────────────┘    │
│                                                  │
│  [ 📸 CAPTURAR ]  (solo en modo manual)          │
│                                                  │
│  ┌──────────────────────────────────────────┐    │
│  │ Resultados:                              │    │
│  │  LOTE:          12345                    │    │
│  │  FABRICACIÓN:   01/2024                  │    │
│  │  VENCIMIENTO:   01/2027                  │    │
│  │  CÓDIGO BARRAS: 7861234567890 (EAN-13)   │    │
│  │  MOTOR:         WindowsMediaOcr          │    │
│  │  CONFIANZA:     0.92                     │    │
│  │  TIEMPO:        1.23s                    │    │
│  └──────────────────────────────────────────┘    │
│                                                  │
│  ┌──────────────────────────────────────────┐    │
│  │ Historial de lecturas:                   │    │
│  │ #1  LOT:12345  V:01/2027  ✅  1.2s      │    │
│  │ #2  LOT:—      V:06/2028  ⚠️  2.1s      │    │
│  └──────────────────────────────────────────┘    │
└──────────────────────────────────────────────────┘
```

**JavaScript APIs usadas**:
- `navigator.mediaDevices.getUserMedia()` → acceso a cámara
- `<video>` + `<canvas>` → preview + captura
- `canvas.toBlob()` → envío a API
- `fetch('/api/ocr/label')` → procesamiento

**Cambios**:
- [ ] Reescribir `index.html` completo con UI moderna
- [ ] CSS responsive (funciona en tablet industrial)
- [ ] Módulo JS cámara (`getUserMedia`, selección de cámara)
- [ ] Módulo JS captura automática (detección de estabilidad)
- [ ] Historial de lecturas en sesión (localStorage)
- [ ] Selector de motor OCR
- [ ] Indicador visual de confianza (verde/amarillo/rojo)

**Tiempo**: ~4 horas

---

### Resumen Opción A

| Tarea | Tiempo | Impacto en precisión |
|-------|--------|---------------------|
| A.1 Ensemble multi-motor | 4h | ⭐⭐⭐⭐⭐ (+15%) |
| A.2 Preprocesamiento CLAHE | 3h | ⭐⭐⭐⭐ (+10%) |
| A.3 Normalización OCR | 2h | ⭐⭐⭐ (+5%) |
| A.4 Barcode multi-rotación | 1.5h | ⭐⭐⭐ (barcode +30%) |
| A.5 Filtrado confianza | 1h | ⭐⭐ (+3%) |
| A.6 UI Web 3 modos | 4h | UX (no afecta precisión) |
| **TOTAL** | **~15.5h** | **+25-30% precisión** |

**Orden de ejecución**: A.1 → A.2 → A.3 → A.5 → A.4 → A.6

---

## OPCIÓN B — Microservicio Python (Máxima precisión)

> **Tiempo estimado**: 3-5 días (después de completar Opción A)
> **Impacto esperado**: +40-50% precisión total (acumulado con Opción A)
> **Dependencia**: Opción A debe estar completa primero

### Arquitectura

```
┌─────────────────────────────────────────────────────────┐
│  OPERADOR (Browser)                                     │
│  ┌───────────────────────────────────────┐              │
│  │ UI Web (servida por .NET API)         │              │
│  │  [Cargar] [📷 Manual] [🔄 Auto]      │              │
│  └──────────────┬────────────────────────┘              │
│                 │ POST /api/ocr/label                   │
│                 ▼                                       │
│  ┌───────────────────────────────────────┐              │
│  │ .NET API (orquestador)                │              │
│  │  → Valida imagen                      │              │
│  │  → Decide: .NET local ó Python        │              │
│  │  → Combina resultados                 │              │
│  │  → Retorna respuesta unificada        │              │
│  └───────┬───────────────┬───────────────┘              │
│          │               │                              │
│    ┌─────▼─────┐   ┌────▼──────────────┐               │
│    │ .NET OCR  │   │ Python Service    │               │
│    │ (actual)  │   │ localhost:8000    │               │
│    │ 3 motores │   │ FastAPI           │               │
│    └───────────┘   └────┬──────────────┘               │
│                         │                              │
│              ┌──────────┼──────────┐                    │
│              ▼          ▼          ▼                    │
│         ┌────────┐ ┌────────┐ ┌────────┐              │
│         │OpenCV  │ │Paddle  │ │pyzbar  │              │
│         │Preproc │ │OCR     │ │Barcode │              │
│         └────────┘ └────────┘ └────────┘              │
└─────────────────────────────────────────────────────────┘
```

### B.1 — Servicio Python con FastAPI
**Proyecto**: `python-ocr-service/`

**Stack**:
- **FastAPI** + **Uvicorn** (API async, alta performance)
- **OpenCV** (preprocesamiento avanzado)
- **PaddleOCR** (motor OCR principal — nativo Python, estable)
- **pyzbar** (decodificación de barcode robusta)
- **numpy** (operaciones de imagen)

**Endpoints**:
```
POST /process          → Procesa imagen completa (OCR + barcode)
POST /preprocess       → Solo preprocesamiento, retorna imagen mejorada
POST /barcode          → Solo detección de códigos de barras
GET  /health           → Health check
```

**Cambios**:
- [ ] Crear proyecto `python-ocr-service/`
- [ ] `requirements.txt` con dependencias
- [ ] `main.py` — FastAPI app
- [ ] `services/preprocessor.py` — Pipeline OpenCV
- [ ] `services/ocr_engine.py` — PaddleOCR wrapper
- [ ] `services/barcode_reader.py` — pyzbar + multi-rotación
- [ ] `services/label_parser.py` — Parser (puede reusar lógica del .NET)
- [ ] `Dockerfile` (opcional, para deployment)
- [ ] Tests con pytest

**Tiempo**: ~8 horas

---

### B.2 — Pipeline de preprocesamiento OpenCV
**Archivo**: `python-ocr-service/services/preprocessor.py`

**Pipeline completo** (ejecutado en secuencia):
```
Imagen original
  │
  ├── 1. Resize inteligente (si < 1600px wide)
  │
  ├── 2. Deskew automático
  │      → Detectar ángulo con Hough Lines
  │      → Rotar para corregir inclinación
  │
  ├── 3. ROI Detection (detección de región de interés)
  │      → Detectar contornos rectangulares (etiqueta)
  │      → Crop solo a la zona de la etiqueta
  │      → Corrección de perspectiva (4 puntos)
  │
  ├── 4. CLAHE (Contrast Limited Adaptive Histogram Equalization)
  │      → clipLimit=2.0, tileGridSize=(8,8)
  │      → Mejora contraste local sin saturar
  │
  ├── 5. Denoising
  │      → cv2.fastNlMeansDenoising (h=10)
  │      → Elimina ruido JPEG sin perder bordes
  │
  ├── 6. Sharpening
  │      → Unsharp mask (sigma=1.0, amount=1.5)
  │      → Bordes más definidos para OCR
  │
  └── 7. Binarización adaptativa
         → cv2.adaptiveThreshold (Gaussian, blockSize=11)
         → Texto negro sobre fondo blanco limpio
```

**Ventajas vs ImageSharp actual**:
- CLAHE es **dramáticamente mejor** que contraste lineal para etiquetas
- Deskew automático resuelve fotos tomadas en ángulo
- ROI detection reduce el ruido de fondo enormemente
- Denoising preserva bordes (vs blur gaussiano que los destruye)

**Cambios**:
- [ ] Implementar pipeline completo con OpenCV
- [ ] Generar múltiples variantes (original + procesada + binarizada)
- [ ] Retornar tanto imagen procesada como datos de calidad
- [ ] Benchmark vs preprocesamiento actual de ImageSharp

**Tiempo**: ~6 horas

---

### B.3 — PaddleOCR nativo en Python
**Archivo**: `python-ocr-service/services/ocr_engine.py`

**Ventajas de PaddleOCR nativo vs wrapper .NET**:
- Modelos oficiales actualizados (PP-OCRv4)
- Soporte GPU (CUDA) si disponible
- API estable (vs PaddleOCRSharp que tiene bugs)
- Detección de texto en ángulo integrada
- Soporte multilenguaje real (español + inglés)

**Configuración**:
```python
ocr = PaddleOCR(
    use_angle_cls=True,     # Detecta y corrige rotación
    lang='es',              # Modelo español
    show_log=False,
    use_gpu=False,          # CPU por defecto (GPU opcional)
    det_db_thresh=0.3,      # Umbral de detección de texto
    rec_batch_num=6,        # Batch size para reconocimiento
)
```

**Cambios**:
- [ ] PaddleOCR wrapper con configuración optimizada
- [ ] Retry con diferentes `det_db_thresh` si primera pasada falla
- [ ] Retornar bounding boxes + confianza por línea
- [ ] Filtrado automático de líneas con confianza < 0.3

**Tiempo**: ~3 horas

---

### B.4 — Barcode robusto con pyzbar + OpenCV
**Archivo**: `python-ocr-service/services/barcode_reader.py`

**Pipeline**:
```
Para cada rotación (0°, 90°, 180°, 270°):
  Para cada preprocesamiento (original, CLAHE, binarizado):
    → pyzbar.decode(image)
    → Si encuentra código → deduplicar y retornar
```

**Tipos soportados**: EAN-13, EAN-8, CODE-128, CODE-39, QR, DataMatrix

**Cambios**:
- [ ] Multi-rotación (4 ángulos)
- [ ] Multi-preprocesamiento (3 variantes)
- [ ] Deduplicación inteligente
- [ ] Validación de checksum para EAN

**Tiempo**: ~2 horas

---

### B.5 — Integración .NET → Python
**Archivo**: `OcrLabelService.cs` (modificar)

**Lógica**:
```csharp
// Si Python service está disponible:
//   1. Enviar imagen a Python (HTTP)
//   2. Recibir resultado procesado
//   3. Fusionar con resultado .NET (ensemble cross-platform)
//
// Si Python no está disponible:
//   → Fallback a pipeline .NET actual (ensemble de 3 motores)
```

**Cambios**:
- [ ] Nuevo `IPythonOcrClient` interface
- [ ] Implementación `HttpPythonOcrClient` con HttpClientFactory
- [ ] Health check periódico al servicio Python
- [ ] Fallback automático si Python no responde
- [ ] Fusión de resultados Python + .NET
- [ ] `appsettings.json` → `"PythonService:BaseUrl": "http://localhost:8000"`

**Tiempo**: ~3 horas

---

### B.6 — UI: Integración visual del servicio Python
**Archivo**: `wwwroot/index.html`

**Cambios**:
- [ ] Indicador de estado del servicio Python (🟢/🔴)
- [ ] Opción en UI: "Usar Python (mayor precisión)" / "Solo .NET (más rápido)"
- [ ] Mostrar comparación de resultados si ambos están disponibles
- [ ] Métricas de tiempo por servicio

**Tiempo**: ~2 horas

---

### Resumen Opción B

| Tarea | Tiempo | Impacto |
|-------|--------|---------|
| B.1 FastAPI service | 8h | Infraestructura base |
| B.2 OpenCV preprocessing | 6h | ⭐⭐⭐⭐⭐ (+20%) |
| B.3 PaddleOCR nativo | 3h | ⭐⭐⭐⭐ (+10%) |
| B.4 Barcode robusto | 2h | ⭐⭐⭐⭐ (barcode +40%) |
| B.5 Integración .NET→Python | 3h | Orquestación |
| B.6 UI integración | 2h | UX |
| **TOTAL** | **~24h** | **+20% adicional sobre Opción A** |

---

## Orden de Ejecución Global

```
SEMANA 1 — Opción A (.NET)
────────────────────────────────────────
Día 1 (mañana):  A.1 Ensemble multi-motor
Día 1 (tarde):   A.2 Preprocesamiento mejorado
Día 2 (mañana):  A.3 Normalización + A.5 Filtrado confianza
Día 2 (tarde):   A.4 Barcode multi-rotación + A.6 UI Web
                  → VALIDAR con 13 imágenes reales
                  → Medir precisión antes/después

SEMANA 2 — Opción B (Python)
────────────────────────────────────────
Día 3 (mañana):  B.1 FastAPI service base
Día 3 (tarde):   B.2 OpenCV preprocessing pipeline
Día 4 (mañana):  B.3 PaddleOCR nativo + B.4 Barcode
Día 4 (tarde):   B.5 Integración .NET→Python
Día 5 (mañana):  B.6 UI integración
Día 5 (tarde):   → VALIDAR con 13 imágenes reales
                  → Comparar: solo .NET vs .NET+Python
                  → Benchmark de tiempos
```

---

## Métricas de Éxito

| Métrica | Estado actual | Meta Opción A | Meta Opción B |
|---------|--------------|---------------|---------------|
| Campos extraídos correctamente | ~50% | ~75% | ~90% |
| Barcode detectados | ~25% | ~55% | ~80% |
| Tiempo promedio por imagen | ~3s | ~4s (3 motores) | ~5s (con Python) |
| False positives (datos incorrectos) | ~15% | ~5% | ~2% |

---

## Modos de Captura (UI Final)

### 1. 📁 Cargar Imagen
- Input file estándar
- Drag & drop
- Útil para pruebas con fotos existentes

### 2. 📷 Captura Manual
- Cámara abierta con preview en vivo
- Operador posiciona producto
- Clic en "Capturar" para tomar foto
- **Caso de uso principal**: estación de trabajo con cámara USB

### 3. 🔄 Captura Automática
- Cámara abierta con preview
- Detección automática de estabilidad (cuando la imagen deja de moverse)
- Captura sin intervención del operador
- Ideal para: operador con ambas manos ocupadas sosteniendo el producto
- Implementación: comparar frames consecutivos, si la diferencia < umbral → capturar

---

## Dependencias a instalar

### Opción A (solo .NET — ya instaladas)
- SixLabors.ImageSharp 3.1.12 ✅
- ZXing.Net.Bindings.ImageSharp.V2 0.16.18 ✅
- Tesseract 5.2.0 ✅
- PaddleOCRSharp 2.0.1 ✅

### Opción B (Python — por instalar)
```bash
pip install fastapi uvicorn python-multipart
pip install opencv-python-headless numpy
pip install paddlepaddle paddleocr
pip install pyzbar Pillow
pip install pytest httpx  # testing
```

---

## Riesgos y Mitigaciones

| Riesgo | Probabilidad | Mitigación |
|--------|-------------|------------|
| PaddleOCR Python lento en CPU | Media | Configurar `rec_batch_num`, reducir resolución a 1600px |
| Cámara USB no accesible desde browser | Baja | `getUserMedia` funciona en Chrome/Edge, verificar HTTPS |
| Servicio Python no inicia | Baja | Fallback automático a .NET solo |
| ImageSharp sin CLAHE nativo | Alta | Implementar versión simplificada por bloques |
| Latencia total > 5s | Media | Early exit cuando todos los campos encontrados |

---

> **Próximo paso**: Implementar Opción A, empezando por A.1 (Ensemble multi-motor).
