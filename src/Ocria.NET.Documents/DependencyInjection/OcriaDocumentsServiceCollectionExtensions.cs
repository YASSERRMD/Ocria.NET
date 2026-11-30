using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Ocria.NET.Documents;

/// <summary>
/// Dependency injection registration extensions for <c>Ocria.NET.Documents</c>.
/// </summary>
public static class OcriaDocumentsServiceCollectionExtensions
{
    /// <summary>
    /// Registers the default <see cref="IOcriaDocumentIngestor"/> (<see cref="DocumentIngestionService"/>) as a singleton.
    /// </summary>
    /// <param name="services">Target service collection.</param>
    /// <param name="defaultLimits">Optional default resource limits for document ingestion.</param>
    /// <returns>The same <paramref name="services"/> instance for chaining.</returns>
    public static IServiceCollection AddOcriaDocuments(
        this IServiceCollection services,
        OcriaResourceLimits? defaultLimits = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        defaultLimits?.Validate();

        services.TryAddSingleton<IOcriaDocumentIngestor>(sp =>
        {
            var effectiveLimits = defaultLimits
                ?? sp.GetService<OcriaRuntimeOptions>()?.ResourceLimits
                ?? OcriaResourceLimits.Default;
            return new DocumentIngestionService(effectiveLimits);
        });

        return services;
    }
}
