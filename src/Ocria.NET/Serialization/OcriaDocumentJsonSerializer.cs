using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ocria.NET.Serialization;

/// <summary>
/// Serializes and deserializes SDK-owned, versioned <see cref="DocumentParseResult"/> JSON documents.
/// </summary>
public static class OcriaDocumentJsonSerializer
{
    private static readonly JsonSerializerOptions IndentedOptions = CreateOptions(indented: true);
    private static readonly JsonSerializerOptions CompactOptions = CreateOptions(indented: false);

    /// <summary>
    /// Serializes a <see cref="DocumentParseResult"/> to UTF-8 JSON preserving Unicode characters (such as Arabic and CJK) without ASCII escaping.
    /// </summary>
    /// <param name="result">Document parse result to serialize.</param>
    /// <param name="indented">When <see langword="true"/>, emits pretty-printed JSON.</param>
    /// <returns>The JSON representation.</returns>
    public static string Serialize(DocumentParseResult result, bool indented = true)
    {
        ArgumentNullException.ThrowIfNull(result);
        return JsonSerializer.Serialize(result, indented ? IndentedOptions : CompactOptions);
    }

    /// <summary>
    /// Writes a <see cref="DocumentParseResult"/> asynchronously to a writable UTF-8 <see cref="Stream"/>.
    /// </summary>
    /// <param name="utf8Destination">Writable output stream.</param>
    /// <param name="result">Document parse result to serialize.</param>
    /// <param name="indented">When <see langword="true"/>, emits pretty-printed JSON.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task representing the asynchronous write.</returns>
    public static Task SerializeAsync(
        Stream utf8Destination,
        DocumentParseResult result,
        bool indented = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(utf8Destination);
        ArgumentNullException.ThrowIfNull(result);
        return JsonSerializer.SerializeAsync(utf8Destination, result, indented ? IndentedOptions : CompactOptions, cancellationToken);
    }

    /// <summary>
    /// Deserializes a <see cref="DocumentParseResult"/> from JSON text.
    /// </summary>
    /// <param name="json">JSON document string.</param>
    /// <returns>The deserialized <see cref="DocumentParseResult"/>.</returns>
    public static DocumentParseResult Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        var result = JsonSerializer.Deserialize<DocumentParseResult>(json, IndentedOptions);
        if (result is null)
        {
            throw new OcriaException(OcriaErrorCode.CorruptDocument, "Document JSON deserialized to null.");
        }

        return result;
    }

    private static JsonSerializerOptions CreateOptions(bool indented) => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = indented,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() }
    };
}
