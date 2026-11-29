using System;
using System.Collections.Generic;
using System.Linq;

namespace Goose2Client.Map
{
    [Flags]
    public enum ZoneSides { None = 0, Up = 1, Right = 2, Down = 4, Left = 8 }

    public enum ZoneCorner { TopLeft, TopRight, BottomRight, BottomLeft }

    public sealed record ZoneTileEdges(int X, int Y, ZoneSides Open,
        IReadOnlyList<ZoneCorner> OuterCorners, IReadOnlyList<ZoneCorner> InnerCorners);

    public sealed record ZoneEdgeRun(ZoneSides Side, int X, int Y, int Length);

    public static class ZoneEdges
    {
        public static List<ZoneTileEdges> Compute(IEnumerable<(int X, int Y)> tiles)
        {
            var set = tiles.ToHashSet();
            var result = new List<ZoneTileEdges>();

            foreach (var (x, y) in set.OrderBy(t => t.Y).ThenBy(t => t.X))
            {
                bool up = !set.Contains((x, y - 1));
                bool right = !set.Contains((x + 1, y));
                bool down = !set.Contains((x, y + 1));
                bool left = !set.Contains((x - 1, y));

                var open = (up ? ZoneSides.Up : 0) | (right ? ZoneSides.Right : 0) |
                           (down ? ZoneSides.Down : 0) | (left ? ZoneSides.Left : 0);

                var outer = new List<ZoneCorner>();
                if (up && left) outer.Add(ZoneCorner.TopLeft);
                if (up && right) outer.Add(ZoneCorner.TopRight);
                if (down && right) outer.Add(ZoneCorner.BottomRight);
                if (down && left) outer.Add(ZoneCorner.BottomLeft);

                var inner = new List<ZoneCorner>();
                if (!up && !left && !set.Contains((x - 1, y - 1))) inner.Add(ZoneCorner.TopLeft);
                if (!up && !right && !set.Contains((x + 1, y - 1))) inner.Add(ZoneCorner.TopRight);
                if (!down && !right && !set.Contains((x + 1, y + 1))) inner.Add(ZoneCorner.BottomRight);
                if (!down && !left && !set.Contains((x - 1, y + 1))) inner.Add(ZoneCorner.BottomLeft);

                result.Add(new ZoneTileEdges(x, y, open, outer, inner));
            }

            return result;
        }

        public static List<ZoneEdgeRun> Runs(IEnumerable<ZoneTileEdges> edges)
        {
            var open = edges.ToDictionary(e => (e.X, e.Y), e => e.Open);
            bool Has(int x, int y, ZoneSides side) => open.TryGetValue((x, y), out var o) && o.HasFlag(side);
            var runs = new List<ZoneEdgeRun>();

            foreach (var (x, y) in open.Keys.OrderBy(t => t.Y).ThenBy(t => t.X))
                foreach (var side in new[] { ZoneSides.Up, ZoneSides.Left, ZoneSides.Right, ZoneSides.Down })
                {
                    if (!Has(x, y, side)) continue;
                    bool horizontal = side is ZoneSides.Up or ZoneSides.Down;
                    var (dx, dy) = horizontal ? (1, 0) : (0, 1);
                    if (Has(x - dx, y - dy, side)) continue;
                    int length = 1;
                    while (Has(x + dx * length, y + dy * length, side)) length++;
                    runs.Add(new ZoneEdgeRun(side, x, y, length));
                }

            return runs;
        }

        public static Dictionary<(int X, int Y), int> Depths(IEnumerable<(int X, int Y)> tiles)
        {
            var set = tiles.ToHashSet();
            var depth = new Dictionary<(int X, int Y), int>();
            var queue = new Queue<(int X, int Y)>();
            (int, int)[] steps = { (0, -1), (1, 0), (0, 1), (-1, 0) };

            foreach (var t in set)
                if (steps.Any(s => !set.Contains((t.X + s.Item1, t.Y + s.Item2))))
                {
                    depth[t] = 0;
                    queue.Enqueue(t);
                }

            while (queue.Count > 0)
            {
                var t = queue.Dequeue();
                foreach (var (dx, dy) in steps)
                {
                    var n = (t.X + dx, t.Y + dy);
                    if (!set.Contains(n) || depth.ContainsKey(n)) continue;
                    depth[n] = depth[t] + 1;
                    queue.Enqueue(n);
                }
            }

            return depth;
        }
    }
}
