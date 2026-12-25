using System;
using System.IO;
using Goose2Client.Diagnostics;
using Xunit;

namespace Goose2Client.Tests;

public class PerformanceDiagnosticsTests
{
    [Fact]
    public void SteadyFramesAreNotSlow()
    {
        var window = new FrameWindow();
        for (int i = 0; i < 60; i++) window.Add(16d);

        var summary = window.Take();

        Assert.Equal(62.5d, summary.AverageFps, 3);
        Assert.Equal(0, summary.Over50Ms);
        Assert.False(summary.IsSlow);
    }

    [Fact]
    public void OneLongFrameMakesTheWindowSlow()
    {
        var window = new FrameWindow();
        for (int i = 0; i < 300; i++) window.Add(10d);
        Assert.True(window.Add(120d));
        Assert.False(window.Add(60d));

        var summary = window.Take();

        Assert.True(summary.AverageFps > 45d);
        Assert.Equal(120d, summary.WorstMs);
        Assert.Equal(2, summary.Over50Ms);
        Assert.True(summary.IsSlow);
    }

    [Fact]
    public void TakeStartsAFreshWindow()
    {
        var window = new FrameWindow();
        window.Add(200d);
        window.Take();

        Assert.Equal(0d, window.TotalMs);
        Assert.Equal(new FrameSummary(0, 0d, 0d, 0), window.Take());
    }

    [Fact]
    public void FileKeepsLinesInOrderAndRollsOverWhenFull()
    {
        string directory = Directory.CreateTempSubdirectory("goose2-diagnostics-").FullName;
        try
        {
            string path = Path.Combine(directory, "perf.log");
            var file = new DiagnosticFile(path, maxBytes: 60);
            file.Write("first");
            file.Write("second");
            file.Write("third");
            file.Flush(TimeSpan.FromSeconds(10));

            string[] old = File.ReadAllLines(file.PreviousPath);
            Assert.Equal(2, old.Length);
            Assert.EndsWith(" first", old[0]);
            Assert.EndsWith(" second", old[1]);
            Assert.EndsWith(" third", Assert.Single(File.ReadAllLines(path)));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
