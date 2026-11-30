// RTL classification rules aligned with run-llama/liteparse (crates/liteparse/src/bidi.rs and ocr/ocria/rec.rs, commit 820d7ded1c59168d88a3f1a8376ebae90e39012e).
// Upstream license: Apache License 2.0, Copyright LlamaIndex, Inc.

using System.Text;

namespace Ocria.NET.Onnx.Recognition;

/// <summary>
/// Provides RTL script detection and RTL-base visual-to-logical reordering for OCRia <c>rec_rtl.onnx</c> outputs.
/// </summary>
public static class RtlBidiReorderer
{
    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="ch"/> belongs to an RTL script block (Hebrew, Arabic, Syriac, Thaana, presentation forms).
    /// </summary>
    /// <param name="ch">Character to test.</param>
    /// <returns><see langword="true"/> if strong RTL.</returns>
    public static bool IsRtlChar(char ch) =>
        (ch >= '\u0590' && ch <= '\u08FF') ||
        (ch >= '\uFB1D' && ch <= '\uFEFF');

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="text"/> contains at least one RTL character.
    /// </summary>
    /// <param name="text">Input text.</param>
    /// <returns><see langword="true"/> if any RTL codepoint is present.</returns>
    public static bool ContainsRtl(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        foreach (var ch in text)
        {
            if (IsRtlChar(ch))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Determines whether a line's base reading direction is right-to-left based on strong directional letters
    /// (ignoring neutral digits, spaces, and punctuation).
    /// </summary>
    /// <param name="text">Line text.</param>
    /// <returns><see langword="true"/> when strong RTL letters outnumber strong LTR letters.</returns>
    public static bool IsRtlText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        var rtl = 0;
        var ltr = 0;
        foreach (var ch in text)
        {
            if (IsRtlChar(ch))
            {
                rtl++;
            }
            else if (char.IsLetter(ch))
            {
                ltr++;
            }
        }

        return rtl > ltr;
    }

    /// <summary>
    /// Reorders a visual left-to-right string emitted by <c>rec_rtl.onnx</c> (<c>visual_rtl = true</c>) into logical reading order
    /// under an RTL paragraph base level, preserving left-to-right runs of digits and Latin letters.
    /// </summary>
    /// <param name="visual">Visual-order recognized string.</param>
    /// <returns>Logical-order Unicode string.</returns>
    public static string VisualToLogical(string visual)
    {
        if (string.IsNullOrEmpty(visual) || !ContainsRtl(visual))
        {
            return visual;
        }

        var chars = visual.ToCharArray();
        var n = chars.Length;

        // Assign UAX #9 simplified embedding levels under base level 1 (RTL):
        // Level 1 = RTL characters & RTL-context neutrals; Level 2 = embedded LTR / European & Arabic-Indic number runs.
        var levels = new byte[n];
        for (var i = 0; i < n; i++)
        {
            var ch = chars[i];
            if (IsRtlChar(ch))
            {
                levels[i] = 1;
            }
            else if (IsEmbeddedLtrCore(ch))
            {
                levels[i] = 2;
            }
            else
            {
                levels[i] = 0; // Neutral, resolved below
            }
        }

        // Resolve neutrals between two Level-2 runs (for example '.', ',', ':', '-', '/', or space between Latin/digits) to Level 2;
        // all other neutrals inherit the RTL paragraph base level 1.
        for (var i = 0; i < n; i++)
        {
            if (levels[i] != 0)
            {
                continue;
            }

            var prevLevel = FindPreviousResolvedLevel(levels, i);
            var nextLevel = FindNextResolvedLevel(levels, i);

            levels[i] = prevLevel == 2 && nextLevel == 2 && IsLtrConnector(chars[i])
                ? (byte)2
                : (byte)1;
        }

        // Step 1: Reverse every contiguous level >= 2 run (level-2 LTR runs inside level-1 RTL).
        ReverseLevelRuns(chars, levels, minLevel: 2);

        // Step 2: Reverse the entire level >= 1 line to convert visual left-to-right into logical right-to-left.
        Array.Reverse(chars);
        Array.Reverse(levels);

        // Mirror paired ASCII brackets sitting at RTL level 1.
        var sb = new StringBuilder(n);
        for (var i = 0; i < n; i++)
        {
            sb.Append(levels[i] == 1 ? MirrorBracket(chars[i]) : chars[i]);
        }

        return sb.ToString();
    }

    private static bool IsEmbeddedLtrCore(char ch) =>
        (ch >= '0' && ch <= '9') ||
        (ch >= '\u0660' && ch <= '\u0669') ||
        (ch >= '\u06F0' && ch <= '\u06F9') ||
        (char.IsLetter(ch) && !IsRtlChar(ch));

    private static bool IsLtrConnector(char ch) =>
        ch is '.' or ',' or ':' or '/' or '-' or '+' or ' ';

    private static byte FindPreviousResolvedLevel(byte[] levels, int index)
    {
        for (var i = index - 1; i >= 0; i--)
        {
            if (levels[i] != 0)
            {
                return levels[i];
            }
        }

        return 1;
    }

    private static byte FindNextResolvedLevel(byte[] levels, int index)
    {
        for (var i = index + 1; i < levels.Length; i++)
        {
            if (levels[i] != 0)
            {
                return levels[i];
            }
        }

        return 1;
    }

    private static void ReverseLevelRuns(char[] chars, byte[] levels, byte minLevel)
    {
        var i = 0;
        while (i < chars.Length)
        {
            if (levels[i] < minLevel)
            {
                i++;
                continue;
            }

            var start = i;
            while (i < chars.Length && levels[i] >= minLevel)
            {
                i++;
            }

            Array.Reverse(chars, start, i - start);
            Array.Reverse(levels, start, i - start);
        }
    }

    private static char MirrorBracket(char ch) => ch switch
    {
        '(' => ')',
        ')' => '(',
        '[' => ']',
        ']' => '[',
        '{' => '}',
        '}' => '{',
        '<' => '>',
        '>' => '<',
        _ => ch
    };
}
