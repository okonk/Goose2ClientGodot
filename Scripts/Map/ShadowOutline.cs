using System;
using System.Collections.Generic;

namespace Goose2Client.Map;

public static class ShadowOutline
{
    private static readonly (int X, int Y)[] Steps = { (1, 0), (0, 1), (-1, 0), (0, -1) };

    // Every loop keeps the solid cells on its right, so holes wind the opposite way to outer edges.
    public static List<List<(int X, int Y)>> Trace(int width, int height, Func<int, int, bool> isSolid)
    {
        bool Solid(int x, int y) => x >= 0 && y >= 0 && x < width && y < height && isSolid(x, y);

        var edges = new HashSet<(int X, int Y, int Direction)>();
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (!Solid(x, y)) continue;
                if (!Solid(x, y - 1)) edges.Add((x, y, 0));
                if (!Solid(x + 1, y)) edges.Add((x + 1, y, 1));
                if (!Solid(x, y + 1)) edges.Add((x + 1, y + 1, 2));
                if (!Solid(x - 1, y)) edges.Add((x, y + 1, 3));
            }

        var loops = new List<List<(int X, int Y)>>();
        foreach (var start in new List<(int X, int Y, int Direction)>(edges))
        {
            if (!edges.Contains(start)) continue;
            var corners = new List<(int X, int Y)>();
            var edge = start;
            do
            {
                edges.Remove(edge);
                int x = edge.X + Steps[edge.Direction].X, y = edge.Y + Steps[edge.Direction].Y;
                int next = edge.Direction;
                foreach (int turn in new[] { 1, 0, 3 })
                {
                    next = (edge.Direction + turn) % 4;
                    if (edges.Contains((x, y, next)) || (x, y, next) == start) break;
                }
                if (next != edge.Direction) corners.Add((x, y));
                edge = (x, y, next);
            }
            while (edge != start);
            loops.Add(corners);
        }

        return loops;
    }
}
