using System.Text;

namespace Ocria.NET.Export;

/// <summary>
/// Exports immutable <see cref="DocumentParseResult"/> instances to plain text and GitHub-Flavored Markdown.
/// </summary>
public static class DocumentExporter
{
    /// <summary>
    /// Exports all parsed pages as plain text separated by blank lines.
    /// </summary>
    /// <param name="result">Parsed document result.</param>
    /// <param name="useRawText">When <see langword="true"/>, emits raw unnormalized text; otherwise emits normalized text.</param>
    /// <returns>Plain text document representation.</returns>
    public static string ToPlainText(DocumentParseResult result, bool useRawText = false)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Pages.Count == 0)
        {
            return useRawText ? result.RawText : result.NormalizedText;
        }

        return string.Join(
            "\n\n",
            result.Pages
                .Select(p => useRawText ? p.RawText : p.NormalizedText)
                .Where(static text => !string.IsNullOrEmpty(text)));
    }

    /// <summary>
    /// Exports a <see cref="DocumentParseResult"/> to Markdown with headings, paragraphs, lists, and pipe-escaped tables.
    /// </summary>
    /// <param name="result">Parsed document result.</param>
    /// <returns>Markdown document string.</returns>
    public static string ToMarkdown(DocumentParseResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var sb = new StringBuilder();
        for (var pIdx = 0; pIdx < result.Pages.Count; pIdx++)
        {
            if (pIdx > 0)
            {
                sb.Append("\n\n---\n\n");
            }

            AppendPageMarkdown(sb, result.Pages[pIdx]);
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Formats a single <see cref="TableResult"/> as a GitHub-Flavored Markdown table.
    /// </summary>
    /// <param name="table">Table structure to render.</param>
    /// <returns>Markdown table string.</returns>
    public static string FormatTableAsMarkdown(TableResult table)
    {
        ArgumentNullException.ThrowIfNull(table);
        if (table.RowCount <= 0 || table.ColumnCount <= 0)
        {
            return string.Empty;
        }

        var grid = new string[table.RowCount, table.ColumnCount];
        for (var r = 0; r < table.RowCount; r++)
        {
            for (var c = 0; c < table.ColumnCount; c++)
            {
                grid[r, c] = string.Empty;
            }
        }

        foreach (var cell in table.Cells)
        {
            if (cell.RowIndex >= 0 && cell.RowIndex < table.RowCount &&
                cell.ColumnIndex >= 0 && cell.ColumnIndex < table.ColumnCount)
            {
                var text = EscapeMarkdownCell(cell.NormalizedText);
                grid[cell.RowIndex, cell.ColumnIndex] = string.IsNullOrEmpty(grid[cell.RowIndex, cell.ColumnIndex])
                    ? text
                    : $"{grid[cell.RowIndex, cell.ColumnIndex]} {text}";
            }
        }

        var sb = new StringBuilder();
        AppendMarkdownRow(sb, grid, 0, table.ColumnCount);
        sb.Append('\n');
        sb.Append('|');
        for (var c = 0; c < table.ColumnCount; c++)
        {
            sb.Append(" --- |");
        }

        for (var r = 1; r < table.RowCount; r++)
        {
            sb.Append('\n');
            AppendMarkdownRow(sb, grid, r, table.ColumnCount);
        }

        return sb.ToString();
    }

    private static void AppendPageMarkdown(StringBuilder sb, PageResult page)
    {
        var itemLookup = page.TextItems.ToDictionary(static it => it.Id, StringComparer.Ordinal);
        var tables = page.Tables ?? [];
        var renderedTables = new HashSet<string>(StringComparer.Ordinal);

        if (page.Blocks is { Count: > 0 })
        {
            for (var bIdx = 0; bIdx < page.Blocks.Count; bIdx++)
            {
                var block = page.Blocks[bIdx];
                if (bIdx > 0 && sb.Length > 0 && !sb.ToString().EndsWith("\n\n", StringComparison.Ordinal))
                {
                    sb.Append("\n\n");
                }

                if (block.Kind == LayoutBlockKind.Table)
                {
                    var matchingTable = FindTableForBlock(block, tables, renderedTables);
                    if (matchingTable is not null)
                    {
                        renderedTables.Add(matchingTable.Id);
                        sb.Append(FormatTableAsMarkdown(matchingTable));
                        continue;
                    }
                }

                var resolvedItems = block.TextItemIds
                    .Where(itemLookup.ContainsKey)
                    .Select(id => itemLookup[id])
                    .Where(static it => !string.IsNullOrWhiteSpace(it.NormalizedText))
                    .ToArray();

                if (resolvedItems.Length == 0)
                {
                    continue;
                }

                var blockLines = GroupItemsIntoLines(resolvedItems);

                switch (block.Kind)
                {
                    case LayoutBlockKind.Heading:
                        sb.Append("## ").Append(string.Join(' ', blockLines));
                        break;
                    case LayoutBlockKind.List:
                        sb.Append(string.Join('\n', blockLines.Select(static line => $"- {line}")));
                        break;
                    default:
                        sb.Append(string.Join('\n', blockLines));
                        break;
                }
            }

            foreach (var table in tables)
            {
                if (renderedTables.Add(table.Id))
                {
                    if (sb.Length > 0)
                    {
                        sb.Append("\n\n");
                    }

                    sb.Append(FormatTableAsMarkdown(table));
                }
            }

            return;
        }

        if (!string.IsNullOrEmpty(page.NormalizedText))
        {
            sb.Append(page.NormalizedText);
        }

        foreach (var table in tables)
        {
            if (sb.Length > 0)
            {
                sb.Append("\n\n");
            }

            sb.Append(FormatTableAsMarkdown(table));
        }
    }

    private static TableResult? FindTableForBlock(
        LayoutBlock block,
        IReadOnlyList<TableResult> tables,
        HashSet<string> alreadyRendered)
    {
        var blockSet = new HashSet<string>(block.TextItemIds, StringComparer.Ordinal);
        foreach (var table in tables)
        {
            if (alreadyRendered.Contains(table.Id))
            {
                continue;
            }

            if (table.Cells.Any(c => c.TextItemIds.Any(blockSet.Contains)))
            {
                return table;
            }
        }

        return null;
    }

    private static string[] GroupItemsIntoLines(TextItem[] items)
    {
        var lines = new List<string>(items.Length);
        var currentLine = new StringBuilder();
        TextItem? previous = null;

        foreach (var item in items)
        {
            var sameLine = previous is not null && (
                (item.LineId is not null && string.Equals(item.LineId, previous.LineId, StringComparison.Ordinal)) ||
                (item.LineId is null && previous.LineId is null && SharesVisualLine(previous.Bounds, item.Bounds)));

            if (sameLine)
            {
                currentLine.Append(' ').Append(item.NormalizedText);
            }
            else
            {
                if (currentLine.Length > 0)
                {
                    lines.Add(currentLine.ToString());
                    currentLine.Clear();
                }

                currentLine.Append(item.NormalizedText);
            }

            previous = item;
        }

        if (currentLine.Length > 0)
        {
            lines.Add(currentLine.ToString());
        }

        return [.. lines];
    }

    private static bool SharesVisualLine(BoundingBox a, BoundingBox b)
    {
        var overlap = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y);
        var minHeight = Math.Max(1.0, Math.Min(a.Height, b.Height));
        return overlap >= 0.45 * minHeight;
    }

    private static void AppendMarkdownRow(StringBuilder sb, string[,] grid, int row, int colCount)
    {
        sb.Append('|');
        for (var c = 0; c < colCount; c++)
        {
            sb.Append(' ').Append(grid[row, c]).Append(" |");
        }
    }

    private static string EscapeMarkdownCell(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        return text
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Replace("|", "\\|", StringComparison.Ordinal)
            .Trim();
    }
}
