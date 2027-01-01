using System.Linq;
using Goose2Client.Map;
using Xunit;

namespace Goose2Client.Tests;

public class ShadowOutlineTests
{
    private static (int X, int Y)[][] Trace(params string[] rows) =>
        ShadowOutline.Trace(rows[0].Length, rows.Length, (x, y) => rows[y][x] == '#').Select(l => l.ToArray()).ToArray();

    private static int TwiceArea((int X, int Y)[] loop) =>
        loop.Select((p, i) => (A: p, B: loop[(i + 1) % loop.Length])).Sum(e => e.A.X * e.B.Y - e.B.X * e.A.Y);

    [Fact]
    public void Open_floor_has_no_outline() => Assert.Empty(Trace("...", "..."));

    [Fact]
    public void A_block_becomes_one_loop_with_only_its_corners()
    {
        var loop = Assert.Single(Trace("....", ".##.", ".##.", "...."));
        Assert.Equal(new[] { (1, 1), (1, 3), (3, 1), (3, 3) }, loop.Order());
        Assert.Equal(8, TwiceArea(loop));
    }

    [Fact]
    public void A_room_inside_solid_rock_winds_the_opposite_way()
    {
        var areas = Trace("####", "#..#", "####").Select(TwiceArea).Order().ToArray();
        Assert.Equal(new[] { -4, 24 }, areas);
    }

    [Fact]
    public void Blocks_touching_only_at_a_corner_stay_separate()
    {
        var loops = Trace("#.", ".#");
        Assert.Equal(2, loops.Length);
        Assert.All(loops, l => Assert.Equal(2, TwiceArea(l)));
    }

    [Fact]
    public void Loops_enclose_exactly_the_solid_cells()
    {
        string[] rows = { "##..#", "#.#.#", "###..", "..###", "#.#.#", "..###" };
        Assert.Equal(2 * rows.Sum(r => r.Count(c => c == '#')), Trace(rows).Sum(TwiceArea));
    }
}
