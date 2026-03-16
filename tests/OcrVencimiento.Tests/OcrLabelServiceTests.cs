using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Xunit;
using OcrVencimiento.Application.Configuration;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Application.Services;
using OcrVencimiento.Domain.Models;

namespace OcrVencimiento.Tests;

public class OcrLabelServiceTests
{
    private readonly IOcrEngine _ocrEngine = Substitute.For<IOcrEngine>();
    private readonly IOcrEngineResolver _engineResolver = Substitute.For<IOcrEngineResolver>();
    private readonly IImagePreprocessor _preprocessor = Substitute.For<IImagePreprocessor>();
    private readonly IBarcodeReader _barcodeReader = Substitute.For<IBarcodeReader>();
    private readonly ILabelParser _parser;
    private readonly OcrLabelService _service;

    public OcrLabelServiceTests()
    {
        _parser = new LabelParser();
        _ocrEngine.EngineName.Returns("TestEngine");
        _engineResolver.Resolve(Arg.Any<string?>()).Returns(_ocrEngine);

        _barcodeReader.DetectAsync(Arg.Any<byte[]>(), Arg.Any<CancellationToken>())
            .Returns(new List<BarcodeResult>());

        _service = new OcrLabelService(
            _engineResolver,
            _preprocessor,
            _parser,
            _barcodeReader,
            NullLogger<OcrLabelService>.Instance,
            Options.Create(new OcrOptions()),
            pythonClient: null);
    }

    [Fact(DisplayName = "ProcessImageAsync: best variant chosen by score")]
    public async Task ProcessImageAsync_MultipleVariants_PicksBestByScore()
    {
        // Arrange
        var imageBytes = new byte[] { 1, 2, 3 };

        _preprocessor.GenerateVariantsAsync(imageBytes, Arg.Any<CancellationToken>())
            .Returns(new List<(string, byte[])>
            {
                ("original", new byte[] { 10 }),
                ("upscale", new byte[] { 20 }),
            });

        // original variant — weak result
        _ocrEngine.RecognizeAsync(Arg.Is<byte[]>(b => b.Length == 1 && b[0] == 10), Arg.Any<CancellationToken>())
            .Returns(new OcrRawOutput
            {
                RawText = "blurry text",
                Detections = [new OcrDetection { Text = "blurry text", Confidence = 0.3 }],
            });

        // upscale variant — good result with label keywords
        _ocrEngine.RecognizeAsync(Arg.Is<byte[]>(b => b.Length == 1 && b[0] == 20), Arg.Any<CancellationToken>())
            .Returns(new OcrRawOutput
            {
                RawText = "LOTE: 12345\nFAB: 01/2024\nVENCE: 01/2027",
                Detections =
                [
                    new OcrDetection { Text = "LOTE: 12345", Confidence = 0.95 },
                    new OcrDetection { Text = "FAB: 01/2024", Confidence = 0.92 },
                    new OcrDetection { Text = "VENCE: 01/2027", Confidence = 0.93 },
                ],
            });

        // Act
        var result = await _service.ProcessImageAsync(imageBytes, ProcessingMode.Label, null, CancellationToken.None);

        // Assert
        result.Lote.Should().Be("12345");
        result.Fabricacion.Should().Be("01/2024");
        result.Vencimiento.Should().Be("01/2027");
        result.StrategyUsed.Should().Contain("upscale");
        result.ElapsedSeconds.Should().BeGreaterThanOrEqualTo(0);
    }

    [Fact(DisplayName = "ProcessImageAsync: no variants returns empty result")]
    public async Task ProcessImageAsync_NoVariants_ReturnsEmptyResult()
    {
        _preprocessor.GenerateVariantsAsync(Arg.Any<byte[]>(), Arg.Any<CancellationToken>())
            .Returns(new List<(string, byte[])>());

        var result = await _service.ProcessImageAsync(new byte[] { 1 }, ProcessingMode.Label, null, CancellationToken.None);

        result.Lote.Should().BeNull();
        result.Fabricacion.Should().BeNull();
        result.Vencimiento.Should().BeNull();
        result.RawText.Should().BeEmpty();
        result.StrategyUsed.Should().Contain("none");
    }

    [Fact(DisplayName = "ProcessImageAsync: failing variant skipped gracefully")]
    public async Task ProcessImageAsync_FailingVariant_SkippedGracefully()
    {
        var imageBytes = new byte[] { 1 };

        _preprocessor.GenerateVariantsAsync(imageBytes, Arg.Any<CancellationToken>())
            .Returns(new List<(string, byte[])>
            {
                ("failing", new byte[] { 10 }),
                ("good", new byte[] { 20 }),
            });

        _ocrEngine.RecognizeAsync(Arg.Is<byte[]>(b => b[0] == 10), Arg.Any<CancellationToken>())
            .Returns<OcrRawOutput>(x => throw new InvalidOperationException("corrupt"));

        _ocrEngine.RecognizeAsync(Arg.Is<byte[]>(b => b[0] == 20), Arg.Any<CancellationToken>())
            .Returns(new OcrRawOutput
            {
                RawText = "L: 555\nV: 03/2026",
                Detections =
                [
                    new OcrDetection { Text = "L: 555", Confidence = 0.9 },
                    new OcrDetection { Text = "V: 03/2026", Confidence = 0.88 },
                ],
            });

        var result = await _service.ProcessImageAsync(imageBytes, ProcessingMode.Label, null, CancellationToken.None);

        result.Lote.Should().Be("555");
        result.Vencimiento.Should().Be("03/2026");
        result.StrategyUsed.Should().Contain("good");
    }

    [Fact(DisplayName = "ProcessImageAsync: confidence statistics calculated")]
    public async Task ProcessImageAsync_Confidence_CalculatedCorrectly()
    {
        _preprocessor.GenerateVariantsAsync(Arg.Any<byte[]>(), Arg.Any<CancellationToken>())
            .Returns(new List<(string, byte[])> { ("v1", new byte[] { 1 }) });

        _ocrEngine.RecognizeAsync(Arg.Any<byte[]>(), Arg.Any<CancellationToken>())
            .Returns(new OcrRawOutput
            {
                RawText = "test",
                Detections =
                [
                    new OcrDetection { Text = "a", Confidence = 0.80 },
                    new OcrDetection { Text = "b", Confidence = 0.90 },
                    new OcrDetection { Text = "c", Confidence = 1.00 },
                ],
            });

        var result = await _service.ProcessImageAsync(new byte[] { 1 }, ProcessingMode.Label, null, CancellationToken.None);

        result.Confidence.Count.Should().Be(3);
        result.Confidence.Min.Should().Be(0.80);
        result.Confidence.Max.Should().Be(1.00);
        result.Confidence.Mean.Should().Be(0.90);
    }

    [Fact(DisplayName = "ProcessImageAsync: barcode mode skips label OCR")]
    public async Task ProcessImageAsync_BarcodeMode_SkipsLabelOcr()
    {
        var imageBytes = new byte[] { 1, 2, 3 };

        _barcodeReader.DetectAsync(imageBytes, Arg.Any<CancellationToken>())
            .Returns(new List<BarcodeResult>
            {
                new("EAN_13", "1234567890123", 1.0),
            });

        var result = await _service.ProcessImageAsync(imageBytes, ProcessingMode.Barcode, null, CancellationToken.None);

        result.Barcodes.Should().HaveCount(1);
        result.Barcodes[0].Value.Should().Be("1234567890123");
        result.Lote.Should().BeNull();
        result.RawText.Should().BeEmpty();

        // Label OCR should NOT have been called
        await _ocrEngine.DidNotReceive().RecognizeAsync(Arg.Any<byte[]>(), Arg.Any<CancellationToken>());
    }

    [Fact(DisplayName = "ProcessImageAsync: all mode runs label and barcode")]
    public async Task ProcessImageAsync_AllMode_RunsLabelAndBarcode()
    {
        var imageBytes = new byte[] { 1, 2, 3 };

        _preprocessor.GenerateVariantsAsync(imageBytes, Arg.Any<CancellationToken>())
            .Returns(new List<(string, byte[])> { ("v1", new byte[] { 10 }) });

        _ocrEngine.RecognizeAsync(Arg.Any<byte[]>(), Arg.Any<CancellationToken>())
            .Returns(new OcrRawOutput
            {
                RawText = "LOTE: 12345\nVENCE: 06/2025",
                Detections = [new OcrDetection { Text = "LOTE: 12345 VENCE: 06/2025", Confidence = 0.9 }],
            });

        _barcodeReader.DetectAsync(imageBytes, Arg.Any<CancellationToken>())
            .Returns(new List<BarcodeResult>
            {
                new("CODE_128", "ABC123", 1.0),
            });

        var result = await _service.ProcessImageAsync(imageBytes, ProcessingMode.All, null, CancellationToken.None);

        result.Lote.Should().Be("12345");
        result.Vencimiento.Should().Be("06/2025");
        result.Barcodes.Should().HaveCount(1);
        result.Barcodes[0].Value.Should().Be("ABC123");
    }
}
