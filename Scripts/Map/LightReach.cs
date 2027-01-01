using System;
using System.Collections.Generic;

namespace Goose2Client.Map;

public readonly record struct WallEdge(float X0, float Y0, float X1, float Y1)
{
    // Outlines keep the wall on the right of each edge, so a light on that side is behind the edge.
    public bool Hides(float x, float y) => (X1 - X0) * (y - Y0) - (Y1 - Y0) * (x - X0) > 0.01f;

    public bool Within(float x, float y, float reach)
    {
        float dx = Math.Max(0f, Math.Max(Math.Min(X0, X1) - x, x - Math.Max(X0, X1)));
        float dy = Math.Max(0f, Math.Max(Math.Min(Y0, Y1) - y, y - Math.Max(Y0, Y1)));
        return dx * dx + dy * dy < reach * reach;
    }
}

public static class LightReach
{
    private const int OpenRays = 32;
    private const float Nudge = 0.0005f;
    private static readonly float Margin = 1f / MathF.Cos(MathF.PI / OpenRays);

    public static List<WallEdge> Edges(IEnumerable<List<(int X, int Y)>> loops, float tile)
    {
        var edges = new List<WallEdge>();
        foreach (var loop in loops)
            for (int i = 0; i < loop.Count; i++)
            {
                var (a, b) = (loop[i], loop[(i + 1) % loop.Count]);
                edges.Add(new WallEdge(a.X * tile, a.Y * tile, b.X * tile, b.Y * tile));
            }
        return edges;
    }

    // Points spread over the flame, held back from walls so none of them ends up on the far side of one.
    public static List<(float X, float Y)> Spread(float x, float y, float size, int count, IReadOnlyList<WallEdge> walls)
    {
        var points = new List<(float, float)>(count);
        for (int i = 0; i < count; i++)
        {
            float angle = i * 2.39996f;
            float dx = MathF.Cos(angle), dy = MathF.Sin(angle);
            float away = size * MathF.Sqrt((i + 0.5f) / count);
            foreach (var wall in walls)
                if (wall.Hides(x, y) && wall.Within(x, y, size * 2f))
                    away = Math.Min(away, Distance(wall, x, y, dx, dy) * 0.5f);
            points.Add((x + dx * away, y + dy * away));
        }
        return points;
    }

    public static List<WallEdge> Near(float x, float y, float reach, IReadOnlyList<WallEdge> walls)
    {
        var near = new List<WallEdge>();
        for (int i = 0; i < walls.Count; i++)
            if (walls[i].Within(x, y, reach * Margin)) near.Add(walls[i]);
        return near;
    }

    // Returns the lit outline around (x, y) as offsets in angle order. Walls are lit right through and
    // stop the light at their far side, so only edges hiding the light count.
    public static List<(float X, float Y)> Outline(float x, float y, float reach, IReadOnlyList<WallEdge> walls)
    {
        float limit = reach * Margin;
        var blocking = new List<WallEdge>();
        var angles = new List<float>();
        for (int i = 0; i < OpenRays; i++)
            angles.Add(-MathF.PI + MathF.Tau * i / OpenRays);

        foreach (var wall in walls)
        {
            if (!wall.Hides(x, y) || !wall.Within(x, y, limit)) continue;
            blocking.Add(wall);
            AddCorner(wall.X0, wall.Y0);
            AddCorner(wall.X1, wall.Y1);
        }

        void AddCorner(float cx, float cy)
        {
            float angle = MathF.Atan2(cy - y, cx - x);
            angles.Add(Wrap(angle - Nudge));
            angles.Add(angle);
            angles.Add(Wrap(angle + Nudge));
        }

        angles.Sort();
        var outline = new List<(float, float)>(angles.Count);
        foreach (float angle in angles)
        {
            float dx = MathF.Cos(angle), dy = MathF.Sin(angle), nearest = limit;
            foreach (var wall in blocking)
                nearest = Math.Min(nearest, Distance(wall, x, y, dx, dy));
            outline.Add((dx * nearest, dy * nearest));
        }
        return outline;
    }

    private static float Wrap(float angle) =>
        angle < -MathF.PI ? angle + MathF.Tau : angle >= MathF.PI ? angle - MathF.Tau : angle;

    private static float Distance(in WallEdge wall, float x, float y, float dx, float dy)
    {
        float ex = wall.X1 - wall.X0, ey = wall.Y1 - wall.Y0;
        float cross = dx * ey - dy * ex;
        if (Math.Abs(cross) < 1e-6f) return float.MaxValue;
        float rx = wall.X0 - x, ry = wall.Y0 - y;
        float along = (rx * ey - ry * ex) / cross;
        float across = (rx * dy - ry * dx) / cross;
        return along >= 0f && across is >= -1e-4f and <= 1.0001f ? along : float.MaxValue;
    }
}
