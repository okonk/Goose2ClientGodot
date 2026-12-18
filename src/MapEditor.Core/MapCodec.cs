using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;

namespace MapEditor.Core;

public static class MapCodec
{
    public const int HeaderSize = 12;
    public const int BytesPerTile = 34;
    public const string SectionMagic = "GSEC";
    public const string LightsTag = "LGHT";
    private const short LightsVersion = 1;
    private const int LightSize = 20;

    // Wire layout, all little-endian: Int16 version, Int16 editor version, Int32 width, Int32 height,
    // then per tile Int32 flags followed by five Int32 graphic, Int16 sheet pairs. Converted Illutia
    // maps append a 404-byte used-sheet index after the tiles; the Godot client ignores it, so does
    // this decoder. Tagged sections follow the tiles only when they start with SectionMagic; each is
    // char[4] tag, Int32 length, payload, and they run to the end of the file.
    public static MapDocument Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderSize)
        {
            throw new MapFormatException(MapFormatError.TruncatedHeader,
                $"Decode: expected at least {HeaderSize} header bytes, got {bytes.Length}.");
        }

        var version = BinaryPrimitives.ReadInt16LittleEndian(bytes);
        var editorVersion = BinaryPrimitives.ReadInt16LittleEndian(bytes[2..]);
        var width = BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]);
        var height = BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]);

        if (editorVersion != MapDocument.SupportedEditorVersion && editorVersion != MapDocument.LegacyEditorVersion)
        {
            throw new MapFormatException(MapFormatError.UnsupportedEditorVersion,
                $"Decode: unsupported editor version {editorVersion}; expected {MapDocument.SupportedEditorVersion} or {MapDocument.LegacyEditorVersion}.");
        }

        if (width < MapDocument.MinDimension || height < MapDocument.MinDimension)
        {
            throw new MapFormatException(MapFormatError.InvalidDimensions,
                $"Decode: invalid dimensions {width}x{height}.");
        }

        if (width > MapDocument.MaxDimension || height > MapDocument.MaxDimension)
        {
            throw new MapFormatException(MapFormatError.OversizedDimensions,
                $"Decode: dimensions {width}x{height} exceed maximum {MapDocument.MaxDimension}.");
        }

        var tileCount = checked(width * height);
        var expectedLength = checked(HeaderSize + BytesPerTile * tileCount);
        if (bytes.Length < expectedLength)
        {
            throw new MapFormatException(MapFormatError.LengthMismatch,
                $"Decode: expected at least {expectedLength} bytes for a {width}x{height} map, got {bytes.Length}.");
        }

        var tiles = new MapTile[tileCount];
        var offset = HeaderSize;
        for (var i = 0; i < tileCount; i++)
        {
            var flags = BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);
            offset += 4;
            var layer0 = DecodeLayer(bytes, ref offset);
            var layer1 = DecodeLayer(bytes, ref offset);
            var layer2 = DecodeLayer(bytes, ref offset);
            var layer3 = DecodeLayer(bytes, ref offset);
            var layer4 = DecodeLayer(bytes, ref offset);
            tiles[i] = new MapTile(flags, layer0, layer1, layer2, layer3, layer4);
        }

        var document = new MapDocument(version, editorVersion, width, height, tiles);
        DecodeSections(bytes[offset..], document);
        return document;
    }

    private static void DecodeSections(ReadOnlySpan<byte> bytes, MapDocument document)
    {
        if (bytes.Length < 4 || !bytes[..4].SequenceEqual("GSEC"u8))
        {
            return;
        }

        var offset = 4;
        var sawLights = false;
        while (offset < bytes.Length)
        {
            if (bytes.Length - offset < 8)
            {
                throw InvalidSection($"truncated section header at byte {offset}");
            }

            var tag = Encoding.ASCII.GetString(bytes.Slice(offset, 4));
            var length = BinaryPrimitives.ReadInt32LittleEndian(bytes[(offset + 4)..]);
            offset += 8;
            if (length < 0 || length > bytes.Length - offset)
            {
                throw InvalidSection($"section {tag} length {length} runs past the end of the file");
            }

            var payload = bytes.Slice(offset, length);
            offset += length;

            if (tag == LightsTag && payload.Length >= 2 && BinaryPrimitives.ReadInt16LittleEndian(payload) == LightsVersion)
            {
                if (sawLights)
                {
                    throw InvalidSection("more than one LGHT section");
                }

                sawLights = true;
                DecodeLights(payload, document.Lights);
            }
            else
            {
                document.ExtraSections.Add(new MapSection(tag, payload.ToArray()));
            }
        }
    }

    private static void DecodeLights(ReadOnlySpan<byte> payload, List<MapLight> lights)
    {
        var offset = 2;
        if (payload.Length < offset + 1)
        {
            throw InvalidSection("LGHT is missing its group count");
        }

        int groupCount = payload[offset++];
        var groups = new string[groupCount];
        for (var i = 0; i < groupCount; i++)
        {
            if (payload.Length < offset + 1)
            {
                throw InvalidSection("LGHT group table is truncated");
            }

            int nameLength = payload[offset++];
            if (payload.Length < offset + nameLength)
            {
                throw InvalidSection("LGHT group name is truncated");
            }

            var name = Encoding.UTF8.GetString(payload.Slice(offset, nameLength));
            offset += nameLength;
            if (!MapLight.IsValidGroupName(name))
            {
                throw InvalidSection($"LGHT group name '{name}' is invalid");
            }

            groups[i] = name;
        }

        if (payload.Length < offset + 4)
        {
            throw InvalidSection("LGHT is missing its light count");
        }

        var count = BinaryPrimitives.ReadInt32LittleEndian(payload[offset..]);
        offset += 4;
        if (count < 0 || (long)count * LightSize != payload.Length - offset)
        {
            throw InvalidSection($"LGHT light count {count} does not match its length");
        }

        for (var i = 0; i < count; i++)
        {
            var light = payload.Slice(offset, LightSize);
            offset += LightSize;
            int group = light[17];
            if (group > groupCount)
            {
                throw InvalidSection($"LGHT light {i} uses group {group} of {groupCount}");
            }

            lights.Add(new MapLight(
                BinaryPrimitives.ReadInt32LittleEndian(light),
                BinaryPrimitives.ReadInt32LittleEndian(light[4..]),
                BinaryPrimitives.ReadUInt16LittleEndian(light[8..]),
                light[10],
                light[11],
                BinaryPrimitives.ReadUInt32LittleEndian(light[12..]),
                (MapLightFlags)light[16],
                group == 0 ? null : groups[group - 1]));
        }
    }

    private static MapFormatException InvalidSection(string detail) =>
        new(MapFormatError.InvalidSection, $"Decode: {detail}.");

    private static MapTileLayer DecodeLayer(ReadOnlySpan<byte> bytes, ref int offset)
    {
        var graphic = BinaryPrimitives.ReadInt32LittleEndian(bytes[offset..]);
        offset += 4;
        var sheet = BinaryPrimitives.ReadInt16LittleEndian(bytes[offset..]);
        offset += 2;
        return new MapTileLayer(sheet, graphic);
    }

    public static byte[] Encode(MapDocument document)
    {
        var tileCount = document.TileCount;
        for (var i = 0; i < tileCount; i++)
        {
            var tile = document.GetTile(i);
            for (var layer = 0; layer < MapDocument.LayerCount; layer++)
            {
                var sheet = tile.GetLayer(layer).Sheet;
                if (sheet < short.MinValue || sheet > short.MaxValue)
                {
                    throw new MapValidationException(MapValidationError.SheetOutOfRange,
                        $"Encode: sheet {sheet} at tile {i}, layer {layer} is outside the Int16 range.");
                }
            }
        }

        var trailer = EncodeSections(document);
        var bytes = new byte[HeaderSize + BytesPerTile * tileCount + trailer.Length];
        trailer.CopyTo(bytes, bytes.Length - trailer.Length);
        BinaryPrimitives.WriteInt16LittleEndian(bytes, document.Version);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(2), document.EditorVersion);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), document.Width);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), document.Height);

        var offset = HeaderSize;
        for (var i = 0; i < tileCount; i++)
        {
            var tile = document.GetTile(i);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), tile.Flags);
            offset += 4;
            for (var layer = 0; layer < MapDocument.LayerCount; layer++)
            {
                var layerValue = tile.GetLayer(layer);
                BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), layerValue.Graphic);
                offset += 4;
                BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(offset), (short)layerValue.Sheet);
                offset += 2;
            }
        }

        return bytes;
    }

    private static byte[] EncodeSections(MapDocument document)
    {
        if (document.Lights.Count == 0 && document.ExtraSections.Count == 0)
        {
            return Array.Empty<byte>();
        }

        var sections = new List<MapSection>();
        if (document.Lights.Count > 0)
        {
            sections.Add(new MapSection(LightsTag, EncodeLights(document.Lights)));
        }

        sections.AddRange(document.ExtraSections);

        var length = 4;
        foreach (var section in sections)
        {
            length += 8 + section.Data.Length;
        }

        var bytes = new byte[length];
        Encoding.ASCII.GetBytes(SectionMagic).CopyTo(bytes, 0);
        var offset = 4;
        foreach (var section in sections)
        {
            if (section.Tag.Length != 4 || Encoding.ASCII.GetByteCount(section.Tag) != 4)
            {
                throw new ArgumentException($"Section tag '{section.Tag}' must be 4 ASCII characters.");
            }

            Encoding.ASCII.GetBytes(section.Tag).CopyTo(bytes, offset);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset + 4), section.Data.Length);
            section.Data.CopyTo(bytes, offset + 8);
            offset += 8 + section.Data.Length;
        }

        return bytes;
    }

    private static byte[] EncodeLights(List<MapLight> lights)
    {
        var groups = new List<string>();
        var groupIndex = new Dictionary<string, int>();
        foreach (var light in lights)
        {
            if (light.Group is null || groupIndex.ContainsKey(light.Group))
            {
                continue;
            }

            if (!MapLight.IsValidGroupName(light.Group))
            {
                throw new MapValidationException(MapValidationError.InvalidLightGroup,
                    $"Encode: light group '{light.Group}' must be 1-{MapLight.MaxGroupNameLength} characters of a-z, 0-9, _ or -.");
            }

            if (groups.Count == byte.MaxValue)
            {
                throw new MapValidationException(MapValidationError.TooManyLightGroups,
                    $"Encode: a map can have at most {byte.MaxValue} light groups.");
            }

            groups.Add(light.Group);
            groupIndex[light.Group] = groups.Count;
        }

        var length = 2 + 1 + 4 + LightSize * lights.Count;
        foreach (var group in groups)
        {
            length += 1 + group.Length;
        }

        var bytes = new byte[length];
        BinaryPrimitives.WriteInt16LittleEndian(bytes, LightsVersion);
        var offset = 2;
        bytes[offset++] = (byte)groups.Count;
        foreach (var group in groups)
        {
            bytes[offset++] = (byte)group.Length;
            offset += Encoding.ASCII.GetBytes(group, bytes.AsSpan(offset));
        }

        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), lights.Count);
        offset += 4;
        foreach (var light in lights)
        {
            var span = bytes.AsSpan(offset, LightSize);
            BinaryPrimitives.WriteInt32LittleEndian(span, light.X);
            BinaryPrimitives.WriteInt32LittleEndian(span[4..], light.Y);
            BinaryPrimitives.WriteUInt16LittleEndian(span[8..], light.Radius);
            span[10] = light.Intensity;
            span[11] = light.Flicker;
            BinaryPrimitives.WriteUInt32LittleEndian(span[12..], light.Color);
            span[16] = (byte)light.Flags;
            span[17] = light.Group is null ? (byte)0 : (byte)groupIndex[light.Group];
            offset += LightSize;
        }

        return bytes;
    }
}
