using System;

namespace Goose2Client.Diagnostics;

public readonly record struct FrameSummary(int Frames, double AverageFps, double WorstMs, int Over50Ms)
{
    public bool IsSlow => AverageFps < 45d || WorstMs >= 100d;
}

public sealed class FrameWindow
{
    private int _frames;
    private int _over50Ms;
    private double _totalMs;
    private double _worstMs;

    public double TotalMs => _totalMs;

    public bool Add(double frameMs)
    {
        _frames++;
        _totalMs += frameMs;
        if (frameMs > 50d) _over50Ms++;
        if (frameMs <= _worstMs) return false;
        _worstMs = frameMs;
        return true;
    }

    public FrameSummary Take()
    {
        var summary = new FrameSummary(_frames, _totalMs > 0d ? _frames * 1000d / _totalMs : 0d, _worstMs, _over50Ms);
        _frames = 0;
        _over50Ms = 0;
        _totalMs = 0d;
        _worstMs = 0d;
        return summary;
    }
}
