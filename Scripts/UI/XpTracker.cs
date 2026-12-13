using System;
using System.Globalization;

namespace Goose2Client.UI;

public sealed class XpTracker
{
    private long? _latestTotal;
    private long _startTotal;
    private DateTime? _startTime;

    public void Observe(long experience, long experienceSold) => _latestTotal = experience + experienceSold;

    public string Command(string? arguments, DateTime now)
    {
        if (_latestTotal is not long total)
            return "No experience data received yet.";

        bool reset = string.Equals(arguments?.Trim(), "reset", StringComparison.OrdinalIgnoreCase);
        if (_startTime is not DateTime start || reset)
        {
            _startTime = now;
            _startTotal = total;
            return "Experience tracking started. Type /xp again to see your experience per hour.";
        }

        TimeSpan elapsed = now - start;
        long gained = total - _startTotal;
        long perHour = elapsed.TotalSeconds >= 1 ? (long)Math.Round(gained / elapsed.TotalHours) : 0;

        return string.Format(CultureInfo.InvariantCulture,
            "Gained {0:N0} experience in {1} ({2:N0} xp/hour). Type /xp reset to restart.",
            gained, FormatElapsed(elapsed), perHour);
    }

    private static string FormatElapsed(TimeSpan elapsed)
    {
        if (elapsed.TotalHours >= 1)
            return $"{(int)elapsed.TotalHours}h {elapsed.Minutes}m";
        if (elapsed.TotalMinutes >= 1)
            return $"{elapsed.Minutes}m {elapsed.Seconds}s";
        return $"{elapsed.Seconds}s";
    }
}
