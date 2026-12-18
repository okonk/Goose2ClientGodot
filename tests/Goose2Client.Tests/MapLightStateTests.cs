using Goose2Client.Map;
using Goose2Client.Network;
using Goose2Client.Network.Packets;
using MapEditor.Core;
using Xunit;

namespace Goose2Client.Tests;

public class MapLightStateTests
{
    private static MapLight Light(MapLightFlags flags, string? group = null)
        => new(16, 16, 112, 255, 0, 0xFFCF80FFu, flags, group);

    [Fact]
    public void NightOnlyLight_FollowsDarkness()
    {
        var state = new MapLightState(new[] { Light(MapLightFlags.NightOnly) });

        Assert.Equal(0f, state.Energy(0, 0f, 0));
        Assert.Equal(0.7f, state.Energy(0, 0.7f, 0), 3);
    }

    [Fact]
    public void AlwaysOnLight_ShinesInDaylight()
    {
        var state = new MapLightState(new[] { Light(MapLightFlags.None) });

        Assert.Equal(1f, state.Energy(0, 0f, 0), 3);
    }

    [Fact]
    public void StartsOffLight_StaysOffUntilItsGroupIsSwitchedOn()
    {
        var state = new MapLightState(new[] { Light(MapLightFlags.StartsOff, "camp"), Light(MapLightFlags.StartsOff) });

        Assert.False(state.IsOn(0));
        state.SetGroup("camp", true);
        Assert.True(state.IsOn(0));
        Assert.False(state.IsOn(1));
    }

    [Fact]
    public void GroupSwitch_TurnsOffLightsThatStartOn()
    {
        var state = new MapLightState(new[] { Light(MapLightFlags.None, "camp"), Light(MapLightFlags.None, "other") });

        state.SetGroup("camp", false);

        Assert.Equal(0f, state.Energy(0, 0.7f, 0));
        Assert.True(state.IsOn(1));
    }

    [Theory]
    [InlineData("MLGcamp,1", "camp", true)]
    [InlineData("MLGhouse-1,0", "house-1", false)]
    public void Mlg_Parses(string wire, string group, bool on)
    {
        var p = (LightGroupPacket)new LightGroupPacket().Parse(new PacketParser(wire, "MLG"));

        Assert.Equal(group, p.Group);
        Assert.Equal(on, p.On);
    }

    [Fact]
    public void Lgt_Parses()
    {
        var p = (LightPacket)new LightPacket().Parse(new PacketParser("LGT7,96,800,4290801919", "LGT"));

        Assert.Equal(7, p.LoginId);
        Assert.Equal(96, p.Radius);
        Assert.Equal(0.8f, p.Intensity, 3);
        Assert.Equal(0xFFC070FFu, p.Color);
        Assert.Equal(0f, p.Flicker);
    }

    [Fact]
    public void Lgt_ParsesOptionalFlicker()
    {
        var p = (LightPacket)new LightPacket().Parse(new PacketParser("LGT7,80,800,4288299263,150", "LGT"));

        Assert.Equal(0.15f, p.Flicker, 3);
    }
}
