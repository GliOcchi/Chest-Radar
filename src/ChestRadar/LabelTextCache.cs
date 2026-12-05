using System;
using System.Text;

namespace ChestRadar;

// Cache displayed names independently from changing cost/distance to avoid repeated tag parsing.
internal sealed class LabelTextCache
{
    private string previousLabel;
    private string displayLabel;
    private int previousCost, previousDistance;
    private bool previousShowDistance, previousQuality;
    private string text;

    public string Get(string label, int cost, bool showDistance, int distance, bool quality = false)
    {
        bool nameChanged = displayLabel == null || previousLabel != label || previousQuality != quality;
        if (text != null && !nameChanged && previousCost == cost &&
            previousShowDistance == showDistance && (!showDistance || previousDistance == distance))
            return text;

        if (nameChanged)
        {
            displayLabel = StripRichText(label);
            if (quality && !ContainsQualityWord(displayLabel)) displayLabel += " [Quality]";
            previousLabel = label;
            previousQuality = quality;
        }
        previousCost = cost;
        previousShowDistance = showDistance;
        previousDistance = distance;
        text = displayLabel;
        if (cost > 0) text += (text.Length > 0 ? " " : "") + "$" + cost;
        if (showDistance) text += (text.Length > 0 ? " " : "") + distance + "m";
        return text;
    }

    private static bool ContainsQualityWord(string label)
    {
        const string word = "Quality";
        for (int start = 0; start < label.Length;)
        {
            int index = label.IndexOf(word, start, StringComparison.OrdinalIgnoreCase);
            if (index < 0) return false;
            int end = index + word.Length;
            if ((index == 0 || !char.IsLetterOrDigit(label[index - 1])) &&
                (end == label.Length || !char.IsLetterOrDigit(label[end]))) return true;
            start = end;
        }
        return false;
    }

    private static string StripRichText(string label)
    {
        if (string.IsNullOrEmpty(label)) return string.Empty;
        StringBuilder builder = null;
        int copiedUntil = 0;
        for (int i = 0; i < label.Length; i++)
        {
            if (label[i] != '<') continue;
            int first = i + 1;
            if (first < label.Length && label[first] == '/') first++;
            if (first >= label.Length || !(char.IsLetter(label[first]) || label[first] == '#')) continue;
            int end = label.IndexOf('>', first);
            if (end < 0) continue;
            if (builder == null) builder = new StringBuilder(label.Length);
            builder.Append(label, copiedUntil, i - copiedUntil);
            copiedUntil = end + 1;
            i = end;
        }
        if (builder == null) return label;
        builder.Append(label, copiedUntil, label.Length - copiedUntil);
        return builder.ToString();
    }
}
