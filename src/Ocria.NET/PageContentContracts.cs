namespace Ocria.NET;

/// <summary>
/// Identifies how text on a page was obtained.
/// </summary>
public enum PageContentSource
{
    /// <summary>
    /// Content source was not determined or is unavailable.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Page text was produced via OCRia ONNX inference on a rendered or input image.
    /// </summary>
    Ocr = 1,

    /// <summary>
    /// Page text was extracted directly from a trustworthy native PDF text layer.
    /// </summary>
    NativeText = 2,

    /// <summary>
    /// Page text combined native PDF text with OCR inference.
    /// </summary>
    Hybrid = 3
}

/// <summary>
/// Classifies a structural layout block on a page.
/// </summary>
public enum LayoutBlockKind
{
    /// <summary>
    /// Unclassified layout block.
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// Prose paragraph block.
    /// </summary>
    Paragraph = 1,

    /// <summary>
    /// Heading or title block.
    /// </summary>
    Heading = 2,

    /// <summary>
    /// Bulleted or numbered list block.
    /// </summary>
    List = 3,

    /// <summary>
    /// Tabular layout block.
    /// </summary>
    Table = 4,

    /// <summary>
    /// Figure or graphic region.
    /// </summary>
    Figure = 5,

    /// <summary>
    /// Running page header region.
    /// </summary>
    Header = 6,

    /// <summary>
    /// Running page footer region.
    /// </summary>
    Footer = 7,

    /// <summary>
    /// Caption associated with a figure or table.
    /// </summary>
    Caption = 8
}

/// <summary>
/// Represents an individual recognized or extracted text item with geometry and reading order.
/// </summary>
public sealed record TextItem
{
    /// <summary>
    /// Gets the stable identifier of this text item within its parent <see cref="DocumentParseResult"/>.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the zero-based page index containing this item.
    /// </summary>
    public required int PageIndex { get; init; }

    /// <summary>
    /// Gets the raw unnormalized text emitted by OCR or native extraction.
    /// </summary>
    public required string RawText { get; init; }

    /// <summary>
    /// Gets the whitespace/script normalized text representation.
    /// </summary>
    public required string NormalizedText { get; init; }

    /// <summary>
    /// Gets the bounding box in the page's declared <see cref="CoordinateSpace"/>.
    /// </summary>
    public required BoundingBox Bounds { get; init; }

    /// <summary>
    /// Gets the zero-based reading order position within the page.
    /// </summary>
    public required int ReadingOrderIndex { get; init; }

    /// <summary>
    /// Gets the recognition confidence in [0.0, 1.0], or <see langword="null"/> when unavailable from the source.
    /// Confidence values are never fabricated.
    /// </summary>
    public double? Confidence { get; init; }

    /// <summary>
    /// Gets the detected script identifier (for example, Latin, Arabic, CJK), or <see langword="null"/> when unavailable.
    /// </summary>
    public string? Script { get; init; }

    /// <summary>
    /// Gets an optional stable line identifier grouping text items on the same logical line.
    /// </summary>
    public string? LineId { get; init; }
}

/// <summary>
/// Represents a structural layout region grouping one or more <see cref="TextItem"/> references.
/// </summary>
public sealed record LayoutBlock
{
    /// <summary>
    /// Gets the stable identifier of this block within its parent <see cref="DocumentParseResult"/>.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the zero-based page index containing this block.
    /// </summary>
    public required int PageIndex { get; init; }

    /// <summary>
    /// Gets the classified kind of layout block.
    /// </summary>
    public required LayoutBlockKind Kind { get; init; }

    /// <summary>
    /// Gets the bounding box of the layout block in the page's coordinate space.
    /// </summary>
    public required BoundingBox Bounds { get; init; }

    /// <summary>
    /// Gets the zero-based reading order position of this block on the page.
    /// </summary>
    public required int ReadingOrderIndex { get; init; }

    /// <summary>
    /// Gets the ordered stable identifiers of <see cref="TextItem"/> elements associated with this block.
    /// </summary>
    public required IReadOnlyList<string> TextItemIds { get; init; }
}

/// <summary>
/// Represents a single cell within an extracted <see cref="TableResult"/>.
/// </summary>
public sealed record TableCell
{
    /// <summary>
    /// Gets the stable identifier of this cell within its parent <see cref="DocumentParseResult"/>.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the zero-based row index of this cell.
    /// </summary>
    public required int RowIndex { get; init; }

    /// <summary>
    /// Gets the zero-based column index of this cell.
    /// </summary>
    public required int ColumnIndex { get; init; }

    /// <summary>
    /// Gets the number of rows spanned by this cell, or <see langword="null"/> when upstream does not emit row spans.
    /// </summary>
    public int? RowSpan { get; init; }

    /// <summary>
    /// Gets the number of columns spanned by this cell, or <see langword="null"/> when upstream does not emit column spans.
    /// </summary>
    public int? ColumnSpan { get; init; }

    /// <summary>
    /// Gets a value indicating whether this cell is a header cell, or <see langword="null"/> when unavailable.
    /// </summary>
    public bool? IsHeader { get; init; }

    /// <summary>
    /// Gets the bounding box of the cell, or <see langword="null"/> when geometry is unavailable.
    /// </summary>
    public BoundingBox? Bounds { get; init; }

    /// <summary>
    /// Gets the raw text inside the cell.
    /// </summary>
    public required string RawText { get; init; }

    /// <summary>
    /// Gets the normalized text inside the cell.
    /// </summary>
    public required string NormalizedText { get; init; }

    /// <summary>
    /// Gets the ordered stable identifiers of <see cref="TextItem"/> elements mapped into this cell.
    /// </summary>
    public required IReadOnlyList<string> TextItemIds { get; init; }
}

/// <summary>
/// Represents a detected table structure on a page.
/// </summary>
public sealed record TableResult
{
    /// <summary>
    /// Gets the stable identifier of this table within its parent <see cref="DocumentParseResult"/>.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the zero-based page index containing this table.
    /// </summary>
    public required int PageIndex { get; init; }

    /// <summary>
    /// Gets the table bounding box, or <see langword="null"/> when unavailable.
    /// </summary>
    public BoundingBox? Bounds { get; init; }

    /// <summary>
    /// Gets the total number of rows detected in the table.
    /// </summary>
    public required int RowCount { get; init; }

    /// <summary>
    /// Gets the total number of columns detected in the table.
    /// </summary>
    public required int ColumnCount { get; init; }

    /// <summary>
    /// Gets a value indicating whether the underlying table model emits row/column span metadata.
    /// </summary>
    public required bool SupportsCellSpans { get; init; }

    /// <summary>
    /// Gets the read-only list of cells belonging to this table.
    /// </summary>
    public required IReadOnlyList<TableCell> Cells { get; init; }
}
