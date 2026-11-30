using System.Globalization;

namespace Ocria.NET;

/// <summary>
/// Generates deterministic, invariant-culture source identifiers stable within a <see cref="DocumentParseResult"/>.
/// </summary>
public static class DocumentIdGenerator
{
    /// <summary>
    /// Creates a deterministic document identifier derived from its lowercase SHA-256 content digest.
    /// </summary>
    /// <param name="contentSha256">64-character lowercase SHA-256 hex digest of the input bytes.</param>
    /// <returns>Stable document identifier (for example, <c>doc-3fbe91ea23492781</c>).</returns>
    public static string CreateDocumentId(string contentSha256)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(contentSha256);
        var prefix = contentSha256.Length >= 16 ? contentSha256[..16] : contentSha256;
        return string.Create(CultureInfo.InvariantCulture, $"doc-{prefix.ToLowerInvariant()}");
    }

    /// <summary>
    /// Creates a stable <see cref="TextItem"/> identifier for a page and reading-order index.
    /// </summary>
    /// <param name="pageIndex">Zero-based page index.</param>
    /// <param name="itemIndex">Zero-based item index.</param>
    /// <returns>Stable text item identifier.</returns>
    public static string CreateTextItemId(int pageIndex, int itemIndex) =>
        string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-t{itemIndex}");

    /// <summary>
    /// Creates a stable line grouping identifier for a page and row index.
    /// </summary>
    /// <param name="pageIndex">Zero-based page index.</param>
    /// <param name="lineIndex">Zero-based line index.</param>
    /// <returns>Stable line identifier.</returns>
    public static string CreateLineId(int pageIndex, int lineIndex) =>
        string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-l{lineIndex}");

    /// <summary>
    /// Creates a stable <see cref="LayoutBlock"/> identifier for a page and block index.
    /// </summary>
    /// <param name="pageIndex">Zero-based page index.</param>
    /// <param name="blockIndex">Zero-based block index.</param>
    /// <returns>Stable layout block identifier.</returns>
    public static string CreateBlockId(int pageIndex, int blockIndex) =>
        string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-blk{blockIndex}");

    /// <summary>
    /// Creates a stable <see cref="TableResult"/> identifier for a page and table index.
    /// </summary>
    /// <param name="pageIndex">Zero-based page index.</param>
    /// <param name="tableIndex">Zero-based table index.</param>
    /// <returns>Stable table identifier.</returns>
    public static string CreateTableId(int pageIndex, int tableIndex) =>
        string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-tbl{tableIndex}");

    /// <summary>
    /// Creates a stable <see cref="TableCell"/> identifier for a page, table, row, and column.
    /// </summary>
    /// <param name="pageIndex">Zero-based page index.</param>
    /// <param name="tableIndex">Zero-based table index.</param>
    /// <param name="rowIndex">Zero-based row index.</param>
    /// <param name="columnIndex">Zero-based column index.</param>
    /// <returns>Stable table cell identifier.</returns>
    public static string CreateTableCellId(int pageIndex, int tableIndex, int rowIndex, int columnIndex) =>
        string.Create(CultureInfo.InvariantCulture, $"p{pageIndex}-tbl{tableIndex}-r{rowIndex}-c{columnIndex}");
}
