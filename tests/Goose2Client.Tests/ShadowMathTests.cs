using System.Linq;
using Goose2Client.Map;
using Xunit;

namespace Goose2Client.Tests;

public class ShadowMathTests
{
    [Fact]
    public void No_light_means_no_shadow() => Assert.Empty(ShadowMath.Pick(new[] { 0f, 0f }, 0f));

    [Fact]
    public void Only_the_strongest_light_casts()
    {
        var picked = ShadowMath.Pick(new[] { 0.1f, 0.9f, 0.5f }, 0f);
        Assert.Equal(1, Assert.Single(picked).Light);
    }

    [Fact]
    public void The_shadow_fades_across_as_another_light_takes_over()
    {
        float Alpha(float a, float b, int light) => ShadowMath.Pick(new[] { a, b }, 0f).FirstOrDefault(p => p.Light == light).Alpha;
        Assert.Equal(0f, Alpha(0.8f, 0.6f, 1), 3);
        Assert.Equal(Alpha(0.7f, 0.7f, 0), Alpha(0.7f, 0.7f, 1), 3);
        for (float b = 0.4f; b < 1.2f; b += 0.01f)
            Assert.InRange(Alpha(0.8f, b + 0.01f, 1) - Alpha(0.8f, b, 1), -0.02f, 0.04f);
    }

    [Fact]
    public void A_light_on_a_wall_front_only_reaches_what_is_in_front()
    {
        Assert.Equal(0f, ShadowMath.InFront(90, 96));
        Assert.Equal(1f, ShadowMath.InFront(128, 96));

        var map = MapEditor.Core.MapDocument.Create(5, 6);
        for (int x = 1; x <= 3; x++)
        {
            map.SetFlags(x, 1, 2);
            for (int y = 2; y <= 3; y++)
            {
                map.SetFlags(x, y, 2);
                map.SetLayer(x, y, 0, new MapEditor.Core.MapTileLayer(5, 1));
                map.SetLayer(x, y, 2, new MapEditor.Core.MapTileLayer(7, 1));
            }
        }
        Assert.Equal(128f, ShadowShape.WallFoot(map, 2, 3));
        Assert.Equal(128f, ShadowShape.WallFoot(map, 2, 2));
        Assert.Null(ShadowShape.WallFoot(map, 2, 4));
        Assert.Null(ShadowShape.WallFoot(map, 2, 1));
    }

    [Fact]
    public void Daylight_washes_shadows_out()
    {
        float night = ShadowMath.Pick(new[] { 0.5f }, 0f)[0].Alpha;
        float day = ShadowMath.Pick(new[] { 0.5f }, 1f)[0].Alpha;
        Assert.True(day < night / 2);
    }

    [Fact]
    public void Shadows_grow_with_distance_up_to_a_limit()
    {
        Assert.True(ShadowMath.Stretch(10, 100) < ShadowMath.Stretch(80, 100));
        Assert.Equal(ShadowMath.Stretch(100, 100), ShadowMath.Stretch(500, 100));
    }

    [Theory]
    [InlineData(16, 16, 112, 16, true)]
    [InlineData(16, 48, 112, 48, false)]
    [InlineData(80, 16, 112, 16, false)]
    public void Walls_between_light_and_character_stop_the_shadow(float x0, float y0, float x1, float y1, bool blocked)
        => Assert.Equal(blocked, ShadowMath.Blocked(x0, y0, x1, y1, (x, y) => x == 2 && y == 0));

    [Fact]
    public void The_sun_crosses_the_sky_and_is_gone_at_night()
    {
        var morning = ShadowMath.Sun(0.35f, false);
        var noon = ShadowMath.Sun(0.5f, false);
        var evening = ShadowMath.Sun(0.65f, false);

        Assert.True(morning.X < 0 && evening.X > 0);
        Assert.True(noon.Stretch < morning.Stretch && noon.Stretch < evening.Stretch);
        Assert.True(ShadowMath.Sun(0.5f, true).Alpha < noon.Alpha);
        foreach (float night in new[] { 0f, 0.2f, 0.25f, 0.8f, 0.99f })
            Assert.True(ShadowMath.Sun(night, false).Alpha < 0.001f);
    }

    [Fact]
    public void Joined_wall_pieces_do_not_cast_but_lone_props_do()
    {
        var map = MapEditor.Core.MapDocument.Create(6, 3);
        foreach (var (x, sheet) in new[] { (0, 7), (1, 7), (3, 7), (4, 8) })
            map.SetLayer(x, 1, 2, new MapEditor.Core.MapTileLayer(sheet, 1));

        bool Alone(int x) => ShadowShape.StandsAlone(map, x, 1);
        Assert.Equal(new[] { false, false, false, true, true, false }, Enumerable.Range(0, 6).Select(Alone));
    }

    [Fact]
    public void Touching_props_share_a_shadow_but_separate_ones_do_not()
    {
        var map = MapEditor.Core.MapDocument.Create(12, 3);
        var props = new[] { (0, 0), (1, 0), (1, 1), (4, 0), (5, 1) };
        var piles = ShadowShape.Piles(map, (x, y) => props.Contains((x, y)));
        Assert.Equal(new[] { 3, 1, 1 }, piles.Select(p => p.Count));

        var row = ShadowShape.Piles(map, (_, y) => y == 2);
        Assert.Equal(12, row.SelectMany(p => p).Distinct().Count());
    }

    [Theory]
    [InlineData(0, -20, true)]
    [InlineData(0, 0, true)]
    [InlineData(32, -20, false)]
    [InlineData(0, -52, false)]
    [InlineData(0, 12, false)]
    public void Only_a_flame_on_the_prop_itself_is_its_own(float right, float down, bool own)
        => Assert.Equal(own, ShadowMath.IsOwnFlame(right, down));

    [Fact]
    public void Only_ground_well_under_a_roof_is_indoors()
    {
        var map = MapEditor.Core.MapDocument.Create(8, 4);
        foreach (var (x, y) in new[] { (1, 1), (2, 1), (3, 1), (4, 1), (1, 2), (2, 2), (3, 2), (6, 2) })
            map.SetLayer(x, y, 4, new MapEditor.Core.MapTileLayer(7, 1));
        Assert.Equal(new[] { new Godot.Rect2(64, 32, 64, 32), new Godot.Rect2(64, 64, 32, 32) }, ShadowShape.Roofs(map, new Godot.Rect2(-50, -50, 500, 500)));
        Assert.Equal(new[] { new Godot.Rect2(64, 32, 32, 32), new Godot.Rect2(64, 64, 32, 32) }, ShadowShape.Roofs(map, new Godot.Rect2(0, 0, 96, 500)));
        Assert.False(ShadowShape.IsIndoors(map, 1, 1));
        Assert.True(ShadowShape.IsIndoors(map, 2, 1));
        Assert.False(ShadowShape.IsIndoors(map, 7, 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_shadow_is_never_mirrored_or_squeezed_to_a_sliver(bool broad)
    {
        for (float angle = 0.01f; angle < 6.28f; angle += 0.05f)
        {
            var away = Godot.Vector2.Right.Rotated(angle);
            var side = ShadowMath.Side(away, broad);
            Assert.True(side.X >= 0f);
            Assert.True(System.Math.Abs(away.Cross(side)) >= 0.39f);
        }
    }

    [Fact]
    public void A_box_shadow_is_convex_and_covers_the_base_and_its_far_end()
    {
        var size = new Godot.Vector2(44, 12);
        var corners = new Godot.Vector2[] { new(-22, 0), new(22, 0), new(-22, -12), new(22, -12) };
        for (float angle = 0.01f; angle < 6.28f; angle += 0.05f)
        {
            var slide = Godot.Vector2.Right.Rotated(angle) * 30f;
            var outline = ShadowMath.BoxShadow(size, slide);
            bool Inside(Godot.Vector2 p)
            {
                var sides = outline.Select((a, i) => (outline[(i + 1) % outline.Length] - a).Cross(p - a)).ToList();
                return sides.All(c => c >= -0.01f) || sides.All(c => c <= 0.01f);
            }
            Assert.All(outline, p => Assert.True(Inside(p)));
            Assert.All(corners, c => Assert.True(Inside(c) && Inside(c + slide)));
        }
    }
}
