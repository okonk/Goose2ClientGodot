using System;

namespace MapEditor.Core;

[Flags]
public enum MapLightFlags : byte
{
    None = 0,
    NightOnly = 1,
    StartsOff = 2,
    NoShadows = 4
}

public sealed record MapLight(
    int X,
    int Y,
    ushort Radius,
    byte Intensity,
    byte Flicker,
    uint Color,
    MapLightFlags Flags,
    string? Group)
{
    public const int MaxGroupNameLength = 32;

    public static bool IsValidGroupName(string name)
    {
        if (name.Length == 0 || name.Length > MaxGroupNameLength)
        {
            return false;
        }

        foreach (var c in name)
        {
            if (!(c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-'))
            {
                return false;
            }
        }

        return true;
    }
}

public sealed record MapSection(string Tag, byte[] Data);
