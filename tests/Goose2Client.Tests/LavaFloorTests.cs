using System.Collections.Generic;
using System.Linq;
using Godot;
using Goose2Client.Map;
using Xunit;

namespace Goose2Client.Tests;

public class LavaFloorTests
{
    [Fact]
    public void A_lone_tile_is_zero_at_its_border_and_deepest_in_the_middle()
    {
        var tiles = new HashSet<(int, int)> { (2, 3) };

        Assert.Equal(0f, LavaFloor.EdgeDistance(tiles, 2, 3, new Vector2(64, 112)));
        Assert.Equal(16f, LavaFloor.EdgeDistance(tiles, 2, 3, MapCoords.TileCenter(2, 3)));
    }

    [Fact]
    public void A_border_shared_with_another_lava_tile_is_not_an_edge()
    {
        var tiles = new HashSet<(int, int)> { (0, 0), (1, 0) };

        Assert.Equal(16f, LavaFloor.EdgeDistance(tiles, 0, 0, new Vector2(32, 16)));
        Assert.Equal(16f, LavaFloor.EdgeDistance(tiles, 1, 0, new Vector2(32, 16)));
    }

    [Fact]
    public void A_missing_diagonal_tile_makes_an_inner_corner()
    {
        var tiles = new HashSet<(int, int)> { (0, 0), (1, 0), (0, 1) };

        Assert.Equal(0f, LavaFloor.EdgeDistance(tiles, 0, 0, new Vector2(32, 32)));
    }

    [Fact]
    public void Lights_are_shared_by_nearby_tiles_and_separate_for_distant_ones()
    {
        var block = Enumerable.Range(0, 9).Select(i => (i % 3, i / 3)).ToList();

        Assert.Equal([MapCoords.TileCenter(1, 1)], LavaFloor.LightCentres(block));
        Assert.Equal(2, LavaFloor.LightCentres([(0, 0), (10, 0)]).Count);
    }
}
