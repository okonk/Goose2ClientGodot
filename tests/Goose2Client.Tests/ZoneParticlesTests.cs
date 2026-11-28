using Godot;
using System.Linq;
using Goose2Client.Map;
using Xunit;

namespace Goose2Client.Tests;

public class ZoneParticlesTests
{
    private static readonly (int X, int Y)[] Plus = { (5, 4), (4, 5), (5, 5), (6, 5), (5, 6) };

    [Fact]
    public void Points_stay_inside_the_zone_tiles()
    {
        var points = ZoneParticles.Points(Plus, seed: 7);

        Assert.Equal(Plus.Length * ZoneParticles.PointsPerTile, points.Length);
        Assert.All(points, p => Assert.Contains(
            (Mathf.FloorToInt(p.X / MapCoords.TileSize), Mathf.FloorToInt(p.Y / MapCoords.TileSize)), Plus));
    }

    [Fact]
    public void Points_stay_inside_negative_tiles()
    {
        var tiles = new (int X, int Y)[] { (-1, -1) };
        var points = ZoneParticles.Points(tiles, seed: 11);

        Assert.Equal(tiles.Length * ZoneParticles.PointsPerTile, points.Length);
        Assert.All(points, p => Assert.Contains(
            (Mathf.FloorToInt(p.X / MapCoords.TileSize), Mathf.FloorToInt(p.Y / MapCoords.TileSize)), tiles));
    }

    [Fact]
    public void The_same_seed_gives_the_same_points()
    {
        Assert.Equal(ZoneParticles.Points(Plus, 7), ZoneParticles.Points(Plus, 7));
        Assert.NotEqual(ZoneParticles.Points(Plus, 7), ZoneParticles.Points(Plus, 8));
    }

    [Fact]
    public void Amount_scales_with_tiles_and_is_capped()
    {
        var heal = ZoneStyles.Get("heal")!;

        Assert.Equal(2, ZoneParticles.Amount(heal, 4));
        Assert.Equal(ZoneParticles.MaxAlive, ZoneParticles.Amount(heal, 361));
        Assert.Equal(1, ZoneParticles.Amount(heal, 1));
    }

    [Fact]
    public void Noise_is_stable_and_in_range()
    {
        Assert.Equal(ZoneParticles.Noise(3, 4, 5, 6), ZoneParticles.Noise(3, 4, 5, 6));
        Assert.All(Enumerable.Range(0, 200), i => Assert.InRange(ZoneParticles.Noise(1, i, -i, 2), 0f, 1f));
    }
}
