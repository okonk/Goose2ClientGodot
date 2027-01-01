using System;
using System.Collections.Generic;
using System.Linq;
using Goose2Client.Map;
using Xunit;

namespace Goose2Client.Tests;

public class LightReachTests
{
    private const float Tile = 32f;

    private static List<WallEdge> Walls(params string[] rows) =>
        LightReach.Edges(ShadowOutline.Trace(rows[0].Length, rows.Length, (x, y) => rows[y][x] == '#'), Tile);

    private static bool Lit(List<(float X, float Y)> outline, float dx, float dy)
    {
        bool inside = false;
        for (int i = 0, j = outline.Count - 1; i < outline.Count; j = i++)
            if (outline[i].Y > dy != outline[j].Y > dy
                && dx < (outline[j].X - outline[i].X) * (dy - outline[i].Y) / (outline[j].Y - outline[i].Y) + outline[i].X)
                inside = !inside;
        return inside;
    }

    [Fact]
    public void In_the_open_the_outline_covers_the_whole_glow()
    {
        var outline = LightReach.Outline(0, 0, 100, Array.Empty<WallEdge>());
        for (float a = 0.05f; a < MathF.Tau; a += 0.1f)
            Assert.True(Lit(outline, MathF.Cos(a) * 99f, MathF.Sin(a) * 99f));
    }

    [Fact]
    public void A_wall_is_lit_itself_but_hides_what_is_behind_it()
    {
        var outline = LightReach.Outline(48, 48, 200, Walls(".......", "...#...", "......."));
        Assert.True(Lit(outline, 110 - 48, 0));
        Assert.False(Lit(outline, 180 - 48, 0));
        Assert.True(Lit(outline, 100 - 48, 88 - 48));
        Assert.True(Lit(outline, -100, 0));
    }

    [Fact]
    public void Light_does_not_leak_out_of_a_room()
    {
        var walls = Walls("#######", "#.....#", "#.....#", "#.....#", "#######");
        var outline = LightReach.Outline(112, 80, 600, walls);
        Assert.All(outline, p =>
        {
            Assert.InRange(p.X + 112, -0.1f, 7 * Tile + 0.1f);
            Assert.InRange(p.Y + 80, -0.1f, 5 * Tile + 0.1f);
        });
    }

    [Fact]
    public void A_wide_flame_never_spreads_through_a_wall()
    {
        var walls = Walls("...", "###", "...");
        var points = LightReach.Spread(48, 60, 20, 12, walls);
        Assert.Equal(12, points.Count);
        Assert.All(points, p => Assert.True(p.Y < 2 * Tile));
        Assert.Contains(points, p => MathF.Abs(p.X - 48) > 8);
    }

    [Fact]
    public void Walls_out_of_reach_change_nothing()
    {
        var far = Walls("....................#");
        Assert.Equal(LightReach.Outline(16, 16, 100, Array.Empty<WallEdge>()), LightReach.Outline(16, 16, 100, far));
    }

    [Fact]
    public void The_outline_runs_around_the_light_in_order()
    {
        var outline = LightReach.Outline(48, 48, 200, Walls(".......", "...#...", "..#...."));
        var angles = outline.Select(p => MathF.Atan2(p.Y, p.X)).ToList();
        for (int i = 2; i < angles.Count; i++)
            Assert.True(angles[i] >= angles[i - 1] - 0.001f);
    }
}
