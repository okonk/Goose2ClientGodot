using System;
using Goose2Client.Network;
using Goose2Client.Network.Packets;
using Xunit;

namespace Goose2Client.Network.Packets.Tests;

public class ParticlePacketTests
{
    [Fact]
    public void CharacterParticleAdd_ParsesIdNameAndDuration()
    {
        var p = (CharacterParticleAddPacket)new CharacterParticleAddPacket().Parse(
            new PacketParser("APC7,heal,8000", "APC"));

        Assert.Equal("APC", p.Prefix);
        Assert.Equal(7, p.LoginId);
        Assert.Equal("heal", p.Name);
        Assert.Equal(8000, p.RemainingMs);
    }

    [Fact]
    public void CharacterParticleAdd_ParsesPersistentDuration()
    {
        var p = (CharacterParticleAddPacket)new CharacterParticleAddPacket().Parse(
            new PacketParser("APC7,heal,-1", "APC"));

        Assert.Equal(-1, p.RemainingMs);
    }

    [Fact]
    public void CharacterParticleAdd_WithoutDuration_Throws()
    {
        Assert.ThrowsAny<Exception>(
            () => new CharacterParticleAddPacket().Parse(new PacketParser("APC7,heal", "APC")));
    }

    [Fact]
    public void CharacterParticleRemove_ParsesIdAndName()
    {
        var p = (CharacterParticleRemovePacket)new CharacterParticleRemovePacket().Parse(
            new PacketParser("APM7,heal", "APM"));

        Assert.Equal("APM", p.Prefix);
        Assert.Equal(7, p.LoginId);
        Assert.Equal("heal", p.Name);
    }

    [Fact]
    public void TileParticleAdd_ParsesTilesZeroBased()
    {
        var p = (TileParticleAddPacket)new TileParticleAddPacket().Parse(
            new PacketParser("RPC10,10,spark,1500", "RPC"));

        Assert.Equal("RPC", p.Prefix);
        Assert.Equal(9, p.X);
        Assert.Equal(9, p.Y);
        Assert.Equal("spark", p.Name);
        Assert.Equal(1500, p.RemainingMs);
    }

    [Fact]
    public void TileParticleAdd_ParsesPersistentDuration()
    {
        var p = (TileParticleAddPacket)new TileParticleAddPacket().Parse(
            new PacketParser("RPC1,1,fog,-1", "RPC"));

        Assert.Equal(0, p.X);
        Assert.Equal(0, p.Y);
        Assert.Equal(-1, p.RemainingMs);
    }

    [Fact]
    public void TileParticleAdd_WithoutDuration_Throws()
    {
        Assert.ThrowsAny<Exception>(
            () => new TileParticleAddPacket().Parse(new PacketParser("RPC10,10,spark", "RPC")));
    }

    [Fact]
    public void TileParticleRemove_ParsesTilesZeroBasedAndName()
    {
        var p = (TileParticleRemovePacket)new TileParticleRemovePacket().Parse(
            new PacketParser("RPM10,10,spark", "RPM"));

        Assert.Equal("RPM", p.Prefix);
        Assert.Equal(9, p.X);
        Assert.Equal(9, p.Y);
        Assert.Equal("spark", p.Name);
    }
}
