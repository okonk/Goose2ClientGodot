using System.Collections.Generic;
using MapEditor.Core;

namespace MapEditor.App.ViewModels;

internal sealed record LightPreset(string Name, ushort Radius, byte Intensity, uint Color, byte Flicker, MapLightFlags Flags)
{
    public MapLight Apply(MapLight light)
        => light with { Radius = Radius, Intensity = Intensity, Color = Color, Flicker = Flicker, Flags = Flags | (light.Flags & MapLightFlags.StartsOff) };

    public bool Matches(MapLight light)
        => light.Radius == Radius && light.Intensity == Intensity && light.Color == Color && light.Flicker == Flicker
            && ((light.Flags ^ Flags) & (MapLightFlags.NightOnly | MapLightFlags.NoShadows)) == 0;
}

internal static class LightPresets
{
    public const ushort MinRadius = 16;
    public const ushort MaxRadius = 512;
    public const int SnapStep = 8;
    public const int DuplicateOffset = 16;

    public static readonly LightPreset Lamp = new("Lamp", 112, 230, 0xFFCF80FFu, 0, MapLightFlags.NightOnly);
    public static readonly LightPreset Torch = new("Torch", 80, 204, 0xFF9A40FFu, 38, MapLightFlags.NightOnly);
    public static readonly LightPreset Campfire = new("Campfire", 144, 255, 0xFF8A30FFu, 51, MapLightFlags.NightOnly);
    public static readonly LightPreset Window = new("Window", 56, 179, 0xFFD890FFu, 0, MapLightFlags.NightOnly);
    public static readonly LightPreset ColdBlue = new("Cold blue", 128, 153, 0x8FC8FFFFu, 0, MapLightFlags.None);
    public static readonly LightPreset RoomFill = new("Room fill", 300, 62, 0xD8C4B8FFu, 0, MapLightFlags.NightOnly | MapLightFlags.NoShadows);

    public static IReadOnlyList<LightPreset> All { get; } = new[] { Lamp, Torch, Campfire, Window, ColdBlue, RoomFill };

    public static LightPreset? Find(MapLight light)
    {
        foreach (LightPreset preset in All)
        {
            if (preset.Matches(light))
            {
                return preset;
            }
        }

        return null;
    }
}
