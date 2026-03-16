using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using OcrVencimiento.Application.Configuration;
using OcrVencimiento.Application.Interfaces;
using OcrVencimiento.Application.Services;
using OcrVencimiento.Application.Strategies;
using OcrVencimiento.Infrastructure.Barcode;
using OcrVencimiento.Infrastructure.Ocr;
using OcrVencimiento.Infrastructure.Preprocessing;
using OcrVencimiento.Infrastructure.Python;

namespace OcrVencimiento.Infrastructure;

/// <summary>
/// Registers all services for the Infrastructure and Application layers.
/// All OCR engines are registered; OcrEngineResolver selects at runtime.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Registers all available OCR engines, barcode reader, and orchestrator.
    /// Engines that fail to initialize (e.g., missing tessdata) are skipped with a warning.
    /// </summary>
    public static IServiceCollection AddOcrInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        // ── Configuration ────────────────────────────────────────
        services.Configure<OcrOptions>(configuration.GetSection(OcrOptions.SectionName));

        // ── OCR Engines ──────────────────────────────────────────
        TryRegisterEngine<WindowsOcrEngine>(services);
        TryRegisterEngine<TesseractOcrEngine>(services);
        TryRegisterEngine<PaddleOcrEngine>(services);

        // Engine resolver — picks the right engine by name
        services.AddSingleton<IOcrEngineResolver>(sp =>
        {
            var allEngines = sp.GetServices<IOcrEngine>()
                .Where(e => e != null)
                .ToList();
            var logger = sp.GetRequiredService<ILogger<OcrEngineResolver>>();
            return new OcrEngineResolver(allEngines, logger);
        });

        // ── Barcode Reader ───────────────────────────────────────
        services.AddSingleton<IBarcodeReader, ZXingBarcodeReader>();

        // ── Image preprocessing ──────────────────────────────────
        services.AddSingleton<IImagePreprocessor, ImageSharpPreprocessor>();

        // ── Parsing pipeline ─────────────────────────────────────
        services.AddSingleton<IOcrTextNormalizer, OcrTextNormalizer>();
        services.AddSingleton<IChronologyValidator, ChronologyValidator>();

        services.AddSingleton<IParsingStrategy, ColumnFormatStrategy>();
        services.AddSingleton<IParsingStrategy, FragmentedColumnStrategy>();
        services.AddSingleton<IParsingStrategy, PrefixFormatStrategy>();
        services.AddSingleton<IParsingStrategy, CrosslineFormatStrategy>();
        services.AddSingleton<IParsingStrategy, IndividualFieldStrategy>();

        services.AddSingleton<ILabelParser, LabelParser>();

        // ── Python OCR Client ────────────────────────────────────
        services.Configure<PythonServiceOptions>(configuration.GetSection(PythonServiceOptions.SectionName));
        services.AddHttpClient("PythonOcr");
        services.AddSingleton<IPythonOcrClient, HttpPythonOcrClient>();

        // ── Orchestrator ─────────────────────────────────────────
        services.AddScoped<IOcrLabelService, OcrLabelService>();

        return services;
    }

    /// <summary>
    /// Tries to register an OCR engine; logs warning and skips on failure.
    /// </summary>
    private static void TryRegisterEngine<TEngine>(IServiceCollection services)
        where TEngine : class, IOcrEngine
    {
        services.AddSingleton<IOcrEngine>(sp =>
        {
            var logger = sp.GetRequiredService<ILogger<TEngine>>();
            try
            {
                return ActivatorUtilities.CreateInstance<TEngine>(sp);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "{Engine} failed to initialize and will not be available", typeof(TEngine).Name);
                return null!;
            }
        });
    }
}
