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
    }
}
