using System.Collections.Generic;
using System.Linq;
using Goose2Client.Map;
using Xunit;

namespace Goose2Client.Tests;

public class ZoneEdgesTests
{
    private static List<(int X, int Y)> Square(int x0, int y0, int size) =>
        (from y in Enumerable.Range(y0, size) from x in Enumerable.Range(x0, size) select (x, y)).ToList();

    private static ZoneTileEdges At(List<ZoneTileEdges> edges, int x, int y) => edges.Single(e => e.X == x && e.Y == y);

    [Fact]
    public void A_single_tile_is_open_on_every_side_with_four_corners()
    {
        var e = Assert.Single(ZoneEdges.Compute(new[] { (5, 5) }));

        Assert.Equal(ZoneSides.Up | ZoneSides.Right | ZoneSides.Down | ZoneSides.Left, e.Open);
        Assert.Equal(4, e.OuterCorners.Count);
        Assert.Empty(e.InnerCorners);
    }

    [Fact]
    public void A_square_has_four_outer_corners_and_no_inner_ones()
    {
        var edges = ZoneEdges.Compute(Square(10, 10, 7));

        Assert.Equal(4, edges.Sum(e => e.OuterCorners.Count));
        Assert.Equal(0, edges.Sum(e => e.InnerCorners.Count));
        Assert.Equal(new[] { ZoneCorner.TopLeft }, At(edges, 10, 10).OuterCorners);
        Assert.Equal(new[] { ZoneCorner.BottomRight }, At(edges, 16, 16).OuterCorners);
        Assert.Equal(ZoneSides.Up, At(edges, 13, 10).Open);
        Assert.Equal(ZoneSides.None, At(edges, 13, 13).Open);
    }

    [Fact]
    public void A_plus_has_inner_corners_at_its_notches()
    {
        var plus = new[] { (5, 4), (4, 5), (5, 5), (6, 5), (5, 6) };

        var edges = ZoneEdges.Compute(plus);

        Assert.Equal(new[] { ZoneCorner.TopLeft, ZoneCorner.TopRight, ZoneCorner.BottomRight, ZoneCorner.BottomLeft },
                     At(edges, 5, 5).InnerCorners);
        Assert.Empty(At(edges, 5, 5).OuterCorners);
        Assert.Equal(ZoneSides.Up | ZoneSides.Left | ZoneSides.Right, At(edges, 5, 4).Open);
    }

    [Fact]
    public void A_zone_clipped_by_the_map_edge_still_outlines_its_remaining_tiles()
    {
        var clipped = Square(-3, -3, 7).Where(t => t.X >= 0 && t.Y >= 0).ToList();

        var edges = ZoneEdges.Compute(clipped);

        Assert.Equal(16, edges.Count);
        Assert.Equal(new[] { ZoneCorner.TopLeft }, At(edges, 0, 0).OuterCorners);
        Assert.Equal(4, edges.Sum(e => e.OuterCorners.Count));
    }

    [Fact]
    public void A_square_has_one_run_per_side()
    {
        var runs = ZoneEdges.Runs(ZoneEdges.Compute(Square(10, 10, 7)));

        Assert.Equal(new[]
        {
            new ZoneEdgeRun(ZoneSides.Up, 10, 10, 7),
            new ZoneEdgeRun(ZoneSides.Left, 10, 10, 7),
            new ZoneEdgeRun(ZoneSides.Right, 16, 10, 7),
            new ZoneEdgeRun(ZoneSides.Down, 10, 16, 7),
        }, runs);
    }

    [Fact]
    public void A_gap_splits_a_run()
    {
        var runs = ZoneEdges.Runs(ZoneEdges.Compute(new[] { (0, 0), (1, 0), (3, 0) }));

        Assert.Equal(new[] { new ZoneEdgeRun(ZoneSides.Up, 0, 0, 2), new ZoneEdgeRun(ZoneSides.Up, 3, 0, 1) },
            runs.Where(r => r.Side == ZoneSides.Up));
    }

    [Fact]
    public void Depth_counts_tiles_in_from_the_nearest_edge()
    {
        var depths = ZoneEdges.Depths(Square(0, 0, 7));

        Assert.Equal(0, depths[(0, 0)]);
        Assert.Equal(0, depths[(3, 6)]);
        Assert.Equal(1, depths[(1, 3)]);
        Assert.Equal(3, depths[(3, 3)]);
    }
}
