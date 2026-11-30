namespace Ocria.NET.Documents;

/// <summary>
/// Identifies supported PDF and image formats strictly from magic byte signatures and fails closed on unknown inputs.
/// </summary>
public static class DocumentFormatSniffer
{
    /// <summary>
    /// Gets the set of concrete document formats supported by Ocria.NET ingestion.
    /// </summary>
    public static IReadOnlyList<DocumentInputFormat> SupportedFormats { get; } =
    [
        DocumentInputFormat.Pdf,
        DocumentInputFormat.Png,
        DocumentInputFormat.Jpeg,
        DocumentInputFormat.WebP,
        DocumentInputFormat.Tiff,
        DocumentInputFormat.Bmp
    ];

    /// <summary>
    /// Detects the format from leading bytes and validates against an optional explicit caller declaration.
    /// </summary>
    /// <param name="header">Leading bytes of the document stream (at least 16 bytes when available).</param>
    /// <param name="declaredFormat">Caller-declared format or <see cref="DocumentInputFormat.Auto"/>.</param>
    /// <returns>The validated concrete <see cref="DocumentInputFormat"/>.</returns>
    /// <exception cref="OcriaUnsupportedFormatException">
    /// Thrown when the signature is unrecognized or disagrees with an explicitly declared format.
    /// </exception>
    public static DocumentInputFormat DetectAndValidate(
        ReadOnlySpan<byte> header,
        DocumentInputFormat declaredFormat = DocumentInputFormat.Auto)
    {
        if (!Enum.IsDefined(declaredFormat))
        {
            throw new OcriaException(OcriaErrorCode.InvalidOptions, "Format specifies an unrecognized DocumentInputFormat value.");
        }

        var detected = TryDetect(header);
        if (detected is null)
        {
            throw new OcriaUnsupportedFormatException(
                "Input stream does not match any supported PDF or image signature.",
                declaredFormat == DocumentInputFormat.Auto ? "unknown" : declaredFormat.ToString());
        }

        if (declaredFormat != DocumentInputFormat.Auto && declaredFormat != detected.Value)
        {
            throw new OcriaUnsupportedFormatException(
                $"Declared format '{declaredFormat}' does not match detected content signature '{detected.Value}'.",
                detected.Value.ToString());
        }

        return detected.Value;
    }

    /// <summary>
    /// Attempts to identify the format from leading header bytes without throwing.
    /// </summary>
    /// <param name="header">Leading document bytes.</param>
    /// <returns>The detected format, or <see langword="null"/> if unrecognized.</returns>
    public static DocumentInputFormat? TryDetect(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 5 &&
            header[0] == (byte)'%' &&
            header[1] == (byte)'P' &&
            header[2] == (byte)'D' &&
            header[3] == (byte)'F' &&
            header[4] == (byte)'-')
        {
            return DocumentInputFormat.Pdf;
        }

        if (header.Length >= 8 &&
            header[0] == 0x89 &&
            header[1] == 0x50 &&
            header[2] == 0x4E &&
            header[3] == 0x47 &&
            header[4] == 0x0D &&
            header[5] == 0x0A &&
            header[6] == 0x1A &&
            header[7] == 0x0A)
        {
            return DocumentInputFormat.Png;
        }

        if (header.Length >= 3 &&
            header[0] == 0xFF &&
            header[1] == 0xD8 &&
            header[2] == 0xFF)
        {
            return DocumentInputFormat.Jpeg;
        }

        if (header.Length >= 12 &&
            header[0] == (byte)'R' &&
            header[1] == (byte)'I' &&
            header[2] == (byte)'F' &&
            header[3] == (byte)'F' &&
            header[8] == (byte)'W' &&
            header[9] == (byte)'E' &&
            header[10] == (byte)'B' &&
            header[11] == (byte)'P')
        {
            return DocumentInputFormat.WebP;
        }

        if (header.Length >= 4 &&
            ((header[0] == 0x49 && header[1] == 0x49 && header[2] == 0x2A && header[3] == 0x00) ||
             (header[0] == 0x4D && header[1] == 0x4D && header[2] == 0x00 && header[3] == 0x2A)))
        {
            return DocumentInputFormat.Tiff;
        }

        if (header.Length >= 2 &&
            header[0] == (byte)'B' &&
            header[1] == (byte)'M')
        {
            return DocumentInputFormat.Bmp;
        }

        return null;
    }
}
