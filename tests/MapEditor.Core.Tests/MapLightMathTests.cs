using MapEditor.Core;
using Xunit;

namespace MapEditor.Core.Tests;

public class MapLightMathTests
{
    private static MapLight Light(byte intensity, byte flicker, MapLightFlags flags) =>
        new(0, 0, 100, intensity, flicker, 0xFFFFFFFFu, flags, null);

    [Fact]
    public void Energy_NightOnlyScalesWithDarkness()
    {
        var light = Light(255, 0, MapLightFlags.NightOnly);

        Assert.Equal(0.0, MapLightMath.Energy(light, 0, 0, 0), 6);
        Assert.Equal(0.7, MapLightMath.Energy(light, 0.7, 0, 0), 6);
    }

    [Fact]
    public void Energy_AlwaysOnIgnoresDarkness()
    {
        var light = Light(204, 0, MapLightFlags.None);

        Assert.Equal(0.8, MapLightMath.Energy(light, 0, 0, 0), 6);
        Assert.Equal(0.8, MapLightMath.Energy(light, 0.7, 0, 0), 6);
    }

    [Fact]
    public void FlickerFactor_IsOneWithoutFlicker()
    {
        var light = Light(255, 0, MapLightFlags.None);

        for (var t = 0.0; t < 10; t += 0.37)
        {
            Assert.Equal(1.0, MapLightMath.FlickerFactor(light, t, 3));
        }
    }

    [Fact]
    public void FlickerFactor_StaysWithinHalfAndVaries()
    {
        var light = Light(255, 255, MapLightFlags.None);
        double min = double.MaxValue;
        double max = double.MinValue;

        for (var t = 0.0; t < 20; t += 0.05)
        {
            double f = MapLightMath.FlickerFactor(light, t, 7);
            min = System.Math.Min(min, f);
            max = System.Math.Max(max, f);
        }

        Assert.InRange(min, 0.5, 1.0);
        Assert.InRange(max, 1.0, 1.5);
        Assert.True(max - min > 0.3);
    }

    [Fact]
    public void FlickerFactor_DiffersBetweenLights()
    {
        var light = Light(255, 255, MapLightFlags.None);

        Assert.NotEqual(MapLightMath.FlickerFactor(light, 1.0, 0), MapLightMath.FlickerFactor(light, 1.0, 1));
    }
}
