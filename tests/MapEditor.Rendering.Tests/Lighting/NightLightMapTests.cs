using System;
using MapEditor.Core;
using MapEditor.Rendering;
using Xunit;

namespace MapEditor.Rendering.Tests.Lighting;

public class NightLightMapTests
{
    private const uint NoTint = 0x000000FFu;

    private static MapLight Light(int x, int y, uint color = 0xFFFFFFFFu, MapLightFlags flags = MapLightFlags.None, byte flicker = 0, ushort radius = 32) =>
        new(x, y, radius, 255, flicker, color, flags, null);

    private static (int R, int G, int B) At(uint[] pixels, int width, int x, int y)
    {
        uint p = pixels[y * width + x];
        return ((int)(p >> 16 & 0xFF), (int)(p >> 8 & 0xFF), (int)(p & 0xFF));
    }

    private static uint[] Build(double darkness, params MapLight[] lights) =>
        NightLightMap.Build(lights, new RenderRect(0, 0, 64, 64), 64, 64, darkness, NoTint, 0);

    [Fact]
    public void NoDarkness_IsWhiteAndOpaque()
    {
        uint[] pixels = Build(0);

        Assert.All(pixels, p => Assert.Equal(0xFFFFFFFFu, p));
    }

    [Fact]
    public void Darkness_DimsUnlitPixels()
    {
        uint[] pixels = Build(0.75);

        Assert.Equal((64, 64, 64), At(pixels, 64, 5, 5));
    }

    [Fact]
    public void Tint_AddsToTheDarkenedBase()
    {
        uint[] pixels = NightLightMap.Build(Array.Empty<MapLight>(), new RenderRect(0, 0, 4, 4), 4, 4, 1.0, 0x204060FFu, 0);

        Assert.Equal((0x20, 0x40, 0x60), At(pixels, 4, 0, 0));
    }

    [Fact]
    public void Light_IsBrighterAtItsCentreThanItsEdgeAndAbsentOutside()
    {
        uint[] pixels = Build(1.0, Light(32, 32, radius: 16));

        int centre = At(pixels, 64, 32, 32).R;
        int edge = At(pixels, 64, 32 + 12, 32).R;
        Assert.True(centre > edge);
        Assert.True(edge > 0);
        Assert.Equal(0, At(pixels, 64, 0, 0).R);
    }

    [Fact]
    public void NightOnlyLight_IsInvisibleWithoutDarkness()
    {
        uint[] lit = Build(0.5, Light(32, 32, flags: MapLightFlags.NightOnly));
        uint[] unlit = Build(0.5);

        Assert.True(At(lit, 64, 32, 32).R > At(unlit, 64, 32, 32).R);
        Assert.All(Build(0, Light(32, 32, flags: MapLightFlags.NightOnly)), p => Assert.Equal(0xFFFFFFFFu, p));
    }

    [Fact]
    public void StartsOffLights_AreSkipped()
    {
        Assert.Equal(Build(1.0), Build(1.0, Light(32, 32, flags: MapLightFlags.StartsOff)));
    }

    [Fact]
    public void Colour_LandsInTheMatchingChannel()
    {
        uint[] pixels = Build(1.0, Light(32, 32, color: 0xFF0000FFu));

        var (r, g, b) = At(pixels, 64, 32, 32);
        Assert.True(r > 200);
        Assert.Equal(0, g);
        Assert.Equal(0, b);
    }

    [Fact]
    public void Brightness_IsClamped()
    {
        uint[] pixels = Build(0, Light(32, 32), Light(32, 32), Light(32, 32));

        Assert.Equal((255, 255, 255), At(pixels, 64, 32, 32));
    }

    [Fact]
    public void OverlappingLights_KeepTheirColour()
    {
        MapLight light = Light(32, 32, 0xFF8040FFu);

        Assert.Equal(At(Build(1, light), 64, 32, 32), At(Build(1, light, light, light), 64, 32, 32));
    }

    [Fact]
    public void Sampling_MapsPixelsToTheWorldRect()
    {
        uint[] pixels = NightLightMap.Build(new[] { Light(132, 32, radius: 16) }, new RenderRect(100, 0, 64, 64), 16, 16, 1.0, NoTint, 0);

        Assert.True(At(pixels, 16, 8, 8).R > 0);
        Assert.Equal(0, At(pixels, 16, 15, 15).R);
    }

    [Fact]
    public void Light_FadesOutWithinItsReachWhateverTheRotation()
    {
        for (int seed = 0; seed < 50; seed++)
        {
            var light = new MapLight(seed * 37, seed * 11, 64, 255, 0, 0xFFFFFFFFu, MapLightFlags.None, null);
            double angle = MapLightMath.Rotation(MapLightMath.Seed(light));
            Assert.Equal(0, MapLightMath.Falloff(MapLightMath.Reach, angle));
            Assert.Equal(1, MapLightMath.Falloff(0, angle));
        }
    }

    [Theory]
    [InlineData(800, 600, 200, 150)]
    [InlineData(4000, 1000, 512, 128)]
    [InlineData(1, 1, 1, 1)]
    public void SizeFor_QuartersAndCapsKeepingAspect(double width, double height, int expectedWidth, int expectedHeight)
    {
        Assert.Equal((expectedWidth, expectedHeight), NightLightMap.SizeFor(new RenderSize(width, height)));
    }
}
