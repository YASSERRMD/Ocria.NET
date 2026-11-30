using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Ocria.NET.Onnx.Pipeline;
using Ocria.NET.Onnx.Runtime;

namespace Ocria.NET.Onnx;

/// <summary>
/// Dependency injection registration extensions for the OCRia-nano-1 ONNX runtime and <see cref="IOcriaParser"/>.
/// </summary>
public static class OcriaOnnxServiceCollectionExtensions
{
    /// <summary>
    /// Registers singleton <see cref="OcriaRuntimeOptions"/>, <see cref="OcriaSessionManager"/>, and <see cref="IOcriaParser"/>.
    /// Call <c>AddOcriaDocuments()</c> alongside this method to register the default PDF/image <see cref="IOcriaDocumentIngestor"/>.
    /// Models are never downloaded silently during registration or inference.
    /// </summary>
    /// <param name="services">Target service collection.</param>
    /// <param name="runtimeOptions">Validated local OCRia runtime options.</param>
    /// <returns>The same <paramref name="services"/> instance for chaining.</returns>
    public static IServiceCollection AddOcriaParser(
        this IServiceCollection services,
        OcriaRuntimeOptions runtimeOptions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(runtimeOptions);
        runtimeOptions.Validate();

        services.TryAddSingleton(runtimeOptions);
        services.TryAddSingleton<IOcriaDiagnosticsObserver>(NullOcriaDiagnosticsObserver.Instance);
        services.TryAddSingleton<OcriaSessionManager>(sp =>
            new OcriaSessionManager(sp.GetRequiredService<OcriaRuntimeOptions>()));
        services.TryAddSingleton<OcriaDocumentParser>(sp =>
            new OcriaDocumentParser(
                sp.GetRequiredService<OcriaSessionManager>(),
                sp.GetRequiredService<IOcriaDocumentIngestor>(),
                sp.GetService<IOcriaDiagnosticsObserver>(),
                ownsSessionManager: false));
        services.TryAddSingleton<IOcriaParser>(sp => sp.GetRequiredService<OcriaDocumentParser>());

        return services;
    }

    /// <summary>
    /// Registers singleton <see cref="OcriaRuntimeOptions"/>, <see cref="OcriaSessionManager"/>, and <see cref="IOcriaParser"/>
    /// using a configuration factory delegate.
    /// </summary>
    /// <param name="services">Target service collection.</param>
    /// <param name="configureOptions">Factory creating validated <see cref="OcriaRuntimeOptions"/>.</param>
    /// <returns>The same <paramref name="services"/> instance for chaining.</returns>
    public static IServiceCollection AddOcriaParser(
        this IServiceCollection services,
        Func<IServiceProvider, OcriaRuntimeOptions> configureOptions)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configureOptions);

        services.TryAddSingleton(sp =>
        {
            var opts = configureOptions(sp);
            ArgumentNullException.ThrowIfNull(opts);
            opts.Validate();
            return opts;
        });
        services.TryAddSingleton<IOcriaDiagnosticsObserver>(NullOcriaDiagnosticsObserver.Instance);
        services.TryAddSingleton<OcriaSessionManager>(sp =>
            new OcriaSessionManager(sp.GetRequiredService<OcriaRuntimeOptions>()));
        services.TryAddSingleton<OcriaDocumentParser>(sp =>
            new OcriaDocumentParser(
                sp.GetRequiredService<OcriaSessionManager>(),
                sp.GetRequiredService<IOcriaDocumentIngestor>(),
                sp.GetService<IOcriaDiagnosticsObserver>(),
                ownsSessionManager: false));
        services.TryAddSingleton<IOcriaParser>(sp => sp.GetRequiredService<OcriaDocumentParser>());

        return services;
    }
}
