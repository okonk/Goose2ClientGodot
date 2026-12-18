using MapEditor.Core;
using MapEditor.Rendering;
using Xunit;

namespace MapEditor.Rendering.Tests.Lighting;

public class LightHitTestTests
{
    private static MapLight Light(int x, int y, ushort radius = 100) =>
        new(x, y, radius, 255, 0, 0xFFFFFFFFu, MapLightFlags.None, null);

    [Fact]
    public void FindLightAt_PicksNearestWithinTolerance()
    {
        var lights = new[] { Light(0, 0), Light(10, 0), Light(100, 100) };

        Assert.Equal(1, LightHitTest.FindLightAt(lights, new RenderPoint(7, 0), 8));
        Assert.Equal(0, LightHitTest.FindLightAt(lights, new RenderPoint(2, 1), 8));
        Assert.Null(LightHitTest.FindLightAt(lights, new RenderPoint(50, 50), 8));
    }

    [Fact]
    public void FindLightAt_TiePrefersTheLaterLight()
    {
        var lights = new[] { Light(0, 0), Light(0, 0) };

        Assert.Equal(1, LightHitTest.FindLightAt(lights, new RenderPoint(0, 0), 8));
    }

    [Fact]
    public void IsOnRing_MatchesTheRadiusBandOnly()
    {
        var light = Light(0, 0, 50);

        Assert.True(LightHitTest.IsOnRing(light, new RenderPoint(53, 0), 5));
        Assert.True(LightHitTest.IsOnRing(light, new RenderPoint(0, -46), 5));
        Assert.False(LightHitTest.IsOnRing(light, new RenderPoint(30, 0), 5));
        Assert.False(LightHitTest.IsOnRing(light, new RenderPoint(0, 0), 5));
    }

    [Theory]
    [InlineData(3.9, 4.1, 8, 0, 8)]
    [InlineData(12.0, 11.9, 8, 16, 8)]
    [InlineData(-3.0, -5.0, 8, 0, -8)]
    [InlineData(17.4, 2.6, 1, 17, 3)]
    public void Snap_RoundsToNearestStep(double x, double y, int step, int expectedX, int expectedY)
    {
        Assert.Equal((expectedX, expectedY), LightHitTest.Snap(new RenderPoint(x, y), step));
    }
}
