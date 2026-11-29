using System.Linq;
using Godot;
using Goose2Client.Map;
using Xunit;

namespace Goose2Client.Tests;

public class ZoneSigilsTests
{
    [Fact]
    public void Sits_in_the_middle_of_the_zone_and_scales_with_its_narrow_side()
    {
        var tiles = (from y in Enumerable.Range(10, 7) from x in Enumerable.Range(20, 9) select (x, y)).ToList();

        var (centre, radius) = ZoneSigils.Placement(tiles);

        Assert.Equal(new Vector2(24.5f * 32, 13.5f * 32), centre);
        Assert.Equal(7 * 32 * ZoneSigils.RadiusFraction, radius, 3);
    }

    [Fact]
    public void Has_no_room_in_a_zone_smaller_than_three_tiles_across()
    {
        var tiles = (from y in Enumerable.Range(0, 2) from x in Enumerable.Range(0, 5) select (x, y)).ToList();

        Assert.Equal(0f, ZoneSigils.Placement(tiles).Radius);
        Assert.Equal(0f, ZoneSigils.Placement(new (int, int)[0]).Radius);
    }
}
