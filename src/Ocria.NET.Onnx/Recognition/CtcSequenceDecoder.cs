// Ported from run-llama/liteparse (crates/liteparse/src/ocr/ocria/rec.rs, commit 820d7ded1c59168d88a3f1a8376ebae90e39012e).
// Upstream license: Apache License 2.0, Copyright LlamaIndex, Inc.

using System.Text;

namespace Ocria.NET.Onnx.Recognition;

/// <summary>
/// Represents a word's normalized horizontal extent [StartFraction, EndFraction] within a line crop.
/// </summary>
/// <param name="StartFraction">Start X share in [0.0, 1.0].</param>
/// <param name="EndFraction">End X share in [0.0, 1.0].</param>
public readonly record struct LineWordSpan(float StartFraction, float EndFraction);

/// <summary>
/// Represents a CTC-decoded line reading before page coordinate backprojection.
/// </summary>
public sealed record DecodedLineReading
{
    /// <summary>
    /// Gets the raw decoded text (with RTL visual-to-logical reordering applied when <c>visual_rtl</c> is enabled).
    /// </summary>
    public required string RawText { get; init; }

    /// <summary>
    /// Gets the whitespace-normalized text representation.
    /// </summary>
    public required string NormalizedText { get; init; }

    /// <summary>
    /// Gets the raw emitted per-character step probabilities (empty when no characters were emitted).
    /// </summary>
    public required IReadOnlyList<float> EmittedStepConfidences { get; init; }

    /// <summary>
    /// Gets the horizontal fractional word spans in [0, 1] for LTR lines (empty for RTL reordered lines).
    /// </summary>
    public required IReadOnlyList<LineWordSpan> WordSpans { get; init; }
}

/// <summary>
/// Decodes raw OCRia-nano-1 CTC token IDs and confidences into text and word spans.
/// </summary>
public static class CtcSequenceDecoder
{
    /// <summary>
    /// Decodes a single <see cref="RawLineSequence"/> using the specified <see cref="RecognitionCharset"/>.
    /// </summary>
    /// <param name="sequence">Raw CTC token IDs and step probabilities.</param>
    /// <param name="charset">Character vocabulary and <c>visual_rtl</c> flag.</param>
    /// <returns>The decoded <see cref="DecodedLineReading"/>.</returns>
    public static DecodedLineReading Decode(RawLineSequence sequence, RecognitionCharset charset)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        ArgumentNullException.ThrowIfNull(charset);

        var tokens = charset.Tokens;
        var ids = sequence.TokenIds;
        var confs = sequence.StepConfidences;
        var count = Math.Min(ids.Length, confs.Length);

        var sb = new StringBuilder(count);
        var emittedConfs = new List<float>(count);
        var spans = new List<(int StartStep, int EndStep)>();
        var inWord = false;
        long prev = 0;

        for (var k = 0; k < count; k++)
        {
            var c = ids[k];
            if (c != 0 && c != prev)
            {
                var tokenIndex = (int)(c - 1);
                if (tokenIndex >= 0 && tokenIndex < tokens.Count)
                {
                    var s = tokens[tokenIndex];
                    sb.Append(s);
                    if (string.IsNullOrWhiteSpace(s))
                    {
                        inWord = false;
                    }
                    else if (inWord && spans.Count > 0)
                    {
                        var last = spans[^1];
                        spans[^1] = (last.StartStep, k);
                    }
                    else
                    {
                        spans.Add((k, k));
                        inWord = true;
                    }
                }

                emittedConfs.Add(confs[k]);
            }

            prev = c;
        }

        var rawText = sb.ToString();
        var wordSpans = new List<LineWordSpan>();

        if (charset.VisualRtl && RtlBidiReorderer.ContainsRtl(rawText))
        {
            rawText = RtlBidiReorderer.VisualToLogical(rawText);
        }
        else if (spans.Count > 0)
        {
            var wl = (float)Math.Max(1, sequence.ResizedWidth);
            var px = (float)Math.Max(1, sequence.TimestepStride);
            foreach (var (a, b) in spans)
            {
                var x0 = MathF.Max(0.0f, (a * px) - px) / wl;
                var x1 = MathF.Min(wl, ((b + 1) * px) + px) / wl;
                wordSpans.Add(new LineWordSpan(x0, x1));
            }
        }

        var normalized = NormalizeLineWhitespace(rawText);
        return new DecodedLineReading
        {
            RawText = rawText,
            NormalizedText = normalized,
            EmittedStepConfidences = emittedConfs,
            WordSpans = wordSpans
        };
    }

    private static string NormalizeLineWhitespace(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
