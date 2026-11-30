namespace Ocria.NET.Onnx.Recognition;

/// <summary>
/// Maps raw per-timestep CTC recognition confidences into validated [0.0, 1.0] scores without fabricating unavailable values.
/// </summary>
public static class ConfidenceMapper
{
    /// <summary>
    /// Computes the arithmetic mean of finite emitted step confidences clamped to [0.0, 1.0],
    /// or <see langword="null"/> when no finite emitted probabilities are present.
    /// </summary>
    /// <param name="stepConfidences">Per-character emitted probabilities from <c>conf</c>.</param>
    /// <returns>The mean confidence in [0.0, 1.0], or <see langword="null"/> when unavailable.</returns>
    public static double? ComputeLineConfidence(IReadOnlyList<float>? stepConfidences)
    {
        if (stepConfidences is null || stepConfidences.Count == 0)
        {
            return null;
        }

        var sum = 0.0;
        var count = 0;
        for (var i = 0; i < stepConfidences.Count; i++)
        {
            var value = stepConfidences[i];
            if (float.IsFinite(value))
            {
                sum += Math.Clamp((double)value, 0.0, 1.0);
                count++;
            }
        }

        return count == 0 ? null : Math.Clamp(sum / count, 0.0, 1.0);
    }

    /// <summary>
    /// Identifies obvious OCR noise readings (empty text, punctuation-only strings with no letter or digit,
    /// or 1-2 character fragments with very low recognition confidence).
    /// </summary>
    /// <param name="text">Recognized normalized text.</param>
    /// <param name="confidence">Mapped line confidence, or <see langword="null"/> if unavailable.</param>
    /// <returns><see langword="true"/> when the reading should be filtered as junk.</returns>
    public static bool IsLikelyJunk(string text, double? confidence)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        var trimmed = text.Trim();
        var hasAlphaNumeric = false;
        foreach (var ch in trimmed)
        {
            if (char.IsLetterOrDigit(ch))
            {
                hasAlphaNumeric = true;
                break;
            }
        }

        if (!hasAlphaNumeric)
        {
            return true;
        }

        if (trimmed.Length <= 2 && confidence is < 0.45)
        {
            return true;
        }

        return false;
    }
}
