using System;
using System.Buffers.Binary;
using System.Linq;
using System.Text;
using MapEditor.Core;
using Xunit;

namespace MapEditor.Core.Tests;

public class MapCodecSectionTests
{
    private static readonly int TilesEnd = MapCodec.HeaderSize + MapCodec.BytesPerTile;

    private static byte[] OneTileMap() => MapCodec.Encode(MapDocument.Create(1, 1));

    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

    private static byte[] Chunk(string tag, byte[] payload)
    {
        var bytes = new byte[8 + payload.Length];
        Encoding.ASCII.GetBytes(tag).CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), payload.Length);
        payload.CopyTo(bytes, 8);
        return bytes;
    }

    private static byte[] Magic => Encoding.ASCII.GetBytes(MapCodec.SectionMagic);

    private static MapLight Lamp(int x = 48, int y = 40, string? group = null) =>
        new(x, y, 112, 230, 0, 0xFFCF80FFu, MapLightFlags.NightOnly, group);

    [Fact]
    public void Encode_MapWithoutLightsOrSectionsHasNoTrailer()
    {
        Assert.Equal(TilesEnd, OneTileMap().Length);
    }

    [Fact]
    public void Lights_RoundTrip()
    {
        var document = MapDocument.Create(1, 1);
        document.Lights.Add(Lamp());
        document.Lights.Add(new MapLight(-5, 70000, 80, 200, 38, 0xFF9A40FFu, MapLightFlags.NightOnly | MapLightFlags.StartsOff | MapLightFlags.NoShadows, "house3"));
        document.Lights.Add(Lamp(1, 2, "house3"));
        document.Lights.Add(Lamp(3, 4, "camp_fire-1"));

        var decoded = MapCodec.Decode(MapCodec.Encode(document));

        Assert.Equal(document.Lights, decoded.Lights);
    }

    [Fact]
    public void Lights_WireLayout()
    {
        var document = MapDocument.Create(1, 1);
        document.Lights.Add(new MapLight(0x01020304, -2, 0x0506, 0x07, 0x08, 0x090A0B0Cu, MapLightFlags.StartsOff, "ab"));

        var bytes = MapCodec.Encode(document);

        var expected = Concat(
            Magic,
            Chunk("LGHT", new byte[]
            {
                0x01, 0x00,                         // version 1
                0x01, 0x02, (byte)'a', (byte)'b',   // 1 group: "ab"
                0x01, 0x00, 0x00, 0x00,             // 1 light
                0x04, 0x03, 0x02, 0x01,             // x
                0xFE, 0xFF, 0xFF, 0xFF,             // y = -2
                0x06, 0x05,                         // radius
                0x07,                               // intensity
                0x08,                               // flicker
                0x0C, 0x0B, 0x0A, 0x09,             // colour
                0x02,                               // flags
                0x01,                               // group index
                0x00, 0x00,                         // reserved
            }));
        Assert.Equal(expected, bytes[TilesEnd..]);
    }

    [Fact]
    public void Encode_OnlyWritesGroupsUsedByLights()
    {
        var document = MapCodec.Decode(Concat(OneTileMap(), Magic, Chunk("LGHT", new byte[]
        {
            0x01, 0x00,
            0x02, 0x01, (byte)'a', 0x01, (byte)'b',
            0x01, 0x00, 0x00, 0x00,
            0, 0, 0, 0, 0, 0, 0, 0, 0x10, 0, 0xFF, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0x01, 0x02, 0, 0,
        })));

        Assert.Equal("b", Assert.Single(document.Lights).Group);
        var groupCount = MapCodec.Encode(document)[TilesEnd + 4 + 8 + 2];
        Assert.Equal(1, groupCount);
    }

    [Fact]
    public void UnknownSections_ArePreservedByteForByte()
    {
        var unknown = Chunk("ZZZZ", new byte[] { 1, 2, 3, 4, 5 });
        var empty = Chunk("EMTY", Array.Empty<byte>());
        var bytes = Concat(OneTileMap(), Magic, unknown, empty);

        var document = MapCodec.Decode(bytes);

        Assert.Equal(new[] { "ZZZZ", "EMTY" }, document.ExtraSections.Select(s => s.Tag));
        Assert.Equal(bytes, MapCodec.Encode(document));
    }

    [Fact]
    public void Lights_AreWrittenBeforeUnknownSections()
    {
        var document = MapCodec.Decode(Concat(OneTileMap(), Magic, Chunk("ZZZZ", new byte[] { 9 })));
        document.Lights.Add(Lamp());

        var encoded = MapCodec.Encode(document);

        Assert.Equal("LGHT", Encoding.ASCII.GetString(encoded, TilesEnd + 4, 4));
        Assert.Equal(Chunk("ZZZZ", new byte[] { 9 }), encoded[^9..]);
        Assert.Equal(document.Lights, MapCodec.Decode(encoded).Lights);
    }

    [Fact]
    public void NewerLightsVersion_IsKeptAsUnknownSection()
    {
        var future = Chunk("LGHT", new byte[] { 0x02, 0x00, 0xAA, 0xBB });
        var bytes = Concat(OneTileMap(), Magic, future);

        var document = MapCodec.Decode(bytes);

        Assert.Empty(document.Lights);
        Assert.Equal("LGHT", Assert.Single(document.ExtraSections).Tag);
        Assert.Equal(bytes, MapCodec.Encode(document));
    }

    [Fact]
    public void LegacySheetIndexTrailer_IsIgnoredAndDroppedOnSave()
    {
        var bytes = Concat(OneTileMap(), Enumerable.Repeat((byte)0x7F, 404).ToArray());

        var document = MapCodec.Decode(bytes);

        Assert.Empty(document.Lights);
        Assert.Empty(document.ExtraSections);
        Assert.Equal(TilesEnd, MapCodec.Encode(document).Length);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(7)]
    [InlineData(10)]
    public void Decode_RejectsTruncatedSection(int cut)
    {
        var full = Concat(OneTileMap(), Magic, Chunk("ZZZZ", new byte[] { 1, 2, 3 }));

        var ex = Assert.Throws<MapFormatException>(() => MapCodec.Decode(full.AsSpan(0, TilesEnd + 4 + cut)));

        Assert.Equal(MapFormatError.InvalidSection, ex.Error);
    }

    [Fact]
    public void Decode_RejectsNegativeSectionLength()
    {
        var chunk = Chunk("ZZZZ", Array.Empty<byte>());
        BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(4), -1);

        var ex = Assert.Throws<MapFormatException>(() => MapCodec.Decode(Concat(OneTileMap(), Magic, chunk)));

        Assert.Equal(MapFormatError.InvalidSection, ex.Error);
    }

    [Theory]
    [InlineData(new byte[] { 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00 })]
    [InlineData(new byte[] { 0x01, 0x00, 0x01, 0x05, (byte)'a' })]
    [InlineData(new byte[] { 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xFF })]
    [InlineData(new byte[] { 0x01, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00,
        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x01, 0, 0 })]
    [InlineData(new byte[] { 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0xEE })]
    [InlineData(new byte[] { 0x01, 0x00, 0x01, 0x01, (byte)'A', 0x00, 0x00, 0x00, 0x00 })]
    public void Decode_RejectsMalformedLights(byte[] payload)
    {
        var ex = Assert.Throws<MapFormatException>(() => MapCodec.Decode(Concat(OneTileMap(), Magic, Chunk("LGHT", payload))));

        Assert.Equal(MapFormatError.InvalidSection, ex.Error);
    }

    [Fact]
    public void Decode_RejectsDuplicateLightsSection()
    {
        var lights = Chunk("LGHT", new byte[] { 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 });

        var ex = Assert.Throws<MapFormatException>(() => MapCodec.Decode(Concat(OneTileMap(), Magic, lights, lights)));

        Assert.Equal(MapFormatError.InvalidSection, ex.Error);
    }

    [Theory]
    [InlineData("")]
    [InlineData("House3")]
    [InlineData("house 3")]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456")]
    public void Encode_RejectsInvalidGroupName(string group)
    {
        var document = MapDocument.Create(1, 1);
        document.Lights.Add(Lamp(group: group));

        var ex = Assert.Throws<MapValidationException>(() => MapCodec.Encode(document));

        Assert.Equal(MapValidationError.InvalidLightGroup, ex.Error);
    }

    [Fact]
    public void Encode_RejectsMoreThan255Groups()
    {
        var document = MapDocument.Create(1, 1);
        for (var i = 0; i < 256; i++)
        {
            document.Lights.Add(Lamp(group: "g" + i));
        }

        var ex = Assert.Throws<MapValidationException>(() => MapCodec.Encode(document));

        Assert.Equal(MapValidationError.TooManyLightGroups, ex.Error);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("house_3-b")]
    [InlineData("abcdefghijklmnopqrstuvwxyz012345")]
    public void IsValidGroupName_AcceptsLowercaseDigitsUnderscoreDash(string group)
    {
        Assert.True(MapLight.IsValidGroupName(group));
    }
}
