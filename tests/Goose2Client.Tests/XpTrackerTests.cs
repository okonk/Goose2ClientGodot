using System;
using Goose2Client.UI;
using Xunit;

namespace Goose2Client.Tests;

public class XpTrackerTests
{
    private static readonly DateTime Start = new(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Command_BeforeAnyExperiencePacket_ReportsNoData()
    {
        var tracker = new XpTracker();

        Assert.Equal("No experience data received yet.", tracker.Command(null, Start));
    }

    [Fact]
    public void Command_FirstUse_StartsTracking()
    {
        var tracker = new XpTracker();
        tracker.Observe(1000, 0);

        Assert.StartsWith("Experience tracking started", tracker.Command(null, Start));
    }

    [Fact]
    public void Command_SecondUse_ReportsGainAndHourlyRate()
    {
        var tracker = new XpTracker();
        tracker.Observe(1000, 0);
        tracker.Command(null, Start);
        tracker.Observe(1500, 0);

        var message = tracker.Command(null, Start.AddMinutes(30));

        Assert.StartsWith("Gained 500 experience in 30m 0s (1,000 xp/hour)", message);
    }

    [Fact]
    public void Command_ExperienceSpentOnStats_StillCountsAsGained()
    {
        var tracker = new XpTracker();
        tracker.Observe(1000, 0);
        tracker.Command(null, Start);
        tracker.Observe(1500, 1500);

        var message = tracker.Command(null, Start.AddHours(1));

        Assert.StartsWith("Gained 2,000 experience in 1h 0m (2,000 xp/hour)", message);
    }

    [Fact]
    public void Command_Reset_RestartsFromCurrentExperience()
    {
        var tracker = new XpTracker();
        tracker.Observe(1000, 0);
        tracker.Command(null, Start);
        tracker.Observe(5000, 0);

        Assert.StartsWith("Experience tracking started", tracker.Command("reset", Start.AddHours(1)));
        tracker.Observe(5100, 0);
        Assert.StartsWith("Gained 100 experience", tracker.Command(null, Start.AddHours(2)));
    }
}
