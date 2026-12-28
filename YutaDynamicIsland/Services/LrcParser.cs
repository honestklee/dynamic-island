using System.Globalization;
using System.Text.RegularExpressions;

namespace YutaDynamicIsland.Services;

/// <summary>
/// Parses synced LRC text into timestamped lines and performs binary search lookup by playback position.
/// </summary>
public static partial class LrcParser
{
    [GeneratedRegex(@"\[(\d+):(\d+(?:\.\d+)?)\]", RegexOptions.Compiled)]
    private static partial Regex TimestampRegex();

    /// <summary>
    /// Parses LRC content into a sorted list of (TimeSpan, string) entries.
    /// Supports multiple timestamps per line (e.g. [00:12.00][01:02.50]Chorus).
    /// </summary>
    public static List<(TimeSpan Time, string Text)> Parse(string? lrcContent)
    {
        var result = new List<(TimeSpan Time, string Text)>();
        if (string.IsNullOrWhiteSpace(lrcContent))
            return result;

        var lines = lrcContent.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line))
                continue;

            var matches = TimestampRegex().Matches(line);
            if (matches.Count == 0)
                continue;

            string text = TimestampRegex().Replace(line, string.Empty).Trim();
            if (string.IsNullOrEmpty(text))
                text = "♪";

            foreach (Match match in matches)
            {
                if (!int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int minutes))
                    continue;
                if (!double.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
                    continue;

                var timestamp = TimeSpan.FromMinutes(minutes) + TimeSpan.FromSeconds(seconds);
                result.Add((timestamp, text));
            }
        }

        result.Sort((a, b) => a.Time.CompareTo(b.Time));
        return result;
    }

    /// <summary>
    /// Binary searches the sorted LRC list for the active lyric line at the given playback position.
    /// Returns -1 if position is before the first timestamp or list is empty.
    /// </summary>
    public static int FindActiveLineIndex(IReadOnlyList<(TimeSpan Time, string Text)> lines, TimeSpan position)
    {
        if (lines.Count == 0 || position < lines[0].Time)
            return -1;

        int low = 0;
        int high = lines.Count - 1;
        int best = 0;

        while (low <= high)
        {
            int mid = low + ((high - low) / 2);
            if (lines[mid].Time <= position)
            {
                best = mid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        return best;
    }
}
