using System;
using System.Collections.Generic;

namespace Goose2Client.Map;

public static class ShadowMath
{
    private const float Darkest = 0.9f;
    private const float FaintLight = 0.08f;
    private const float Rival = 0.75f;
    private const float FrontFade = 24f;

    // Only the strongest light casts. One nearly as strong shares the shadow, so it fades across between them.
    public static List<(int Light, float Alpha)> Pick(IReadOnlyList<float> strengths, float ambient)
    {
        float total = ambient + FaintLight, strongest = 0f, shares = 0f;
        foreach (float strength in strengths)
        {
            total += strength;
            strongest = Math.Max(strongest, strength);
        }

        var picked = new List<(int, float)>();
        if (strongest <= 0f) return picked;
        float Share(float strength) => Math.Max(0f, (strength / strongest - Rival) / (1f - Rival));
        foreach (float strength in strengths) shares += Share(strength);
        for (int i = 0; i < strengths.Count; i++)
            if (Share(strengths[i]) is > 0f and var share)
                picked.Add((i, Darkest * strengths[i] / total * share / shares));
        return picked;
    }

    // Where the art's right-hand side points on the ground. It always keeps to the right of the screen, or lights
    // above a character would mirror its shadow.
    public static Godot.Vector2 Side(Godot.Vector2 away, bool broad)
    {
        float depth = away.Y > 0f ? -away.X : away.X;
        return broad ? new(0.5f + 0.5f * Math.Abs(away.Y), depth * 0.4f) : new(Math.Abs(away.Y), depth);
    }

    // The ground a box covers, stretched along the slide. The box stands on the origin and reaches back from it.
    public static Godot.Vector2[] BoxShadow(Godot.Vector2 size, Godot.Vector2 slide)
    {
        float x = slide.X < 0f ? -size.X / 2f : size.X / 2f;
        var (near, far) = slide.Y < 0f ? (0f, -size.Y) : (-size.Y, 0f);
        return
        [
            new(-x, near), new(x, near), new Godot.Vector2(x, near) + slide,
            new Godot.Vector2(x, far) + slide, new Godot.Vector2(-x, far) + slide, new(-x, far),
        ];
    }

    public static bool IsOwnFlame(float right, float down) => Math.Abs(right) < 16f && down is > -40f and < 8f;

    public static float InFront(float feetY, float wallFoot) => Math.Clamp((feetY - wallFoot) / FrontFade, 0f, 1f);

    public static float Stretch(float distance, float reach) => 0.9f + 0.9f * Math.Clamp(distance / reach, 0f, 1f);

    // Time of day runs 0..1 from midnight, with the sun up between a quarter and three quarters.
    public static (float X, float Y, float Stretch, float Alpha) Sun(float timeOfDay, bool overcast)
    {
        float across = Math.Clamp((timeOfDay - 0.25f) * 2f, 0f, 1f);
        float height = MathF.Sin(across * MathF.PI);
        float x = MathF.Cos(across * MathF.PI) * -1f, y = -0.45f;
        float length = MathF.Sqrt(x * x + y * y);
        float alpha = 0.42f * Math.Clamp(height * 3f, 0f, 1f) * (overcast ? 0.3f : 1f);
        return (x / length, y / length, 1.35f - 0.75f * height, alpha);
    }

    public static bool Blocked(float x0, float y0, float x1, float y1, Func<int, int, bool> isSolid)
    {
        const float step = MapEditor.Core.MapDocument.TilePixels / 4f;
        int steps = (int)Math.Ceiling(Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)) / step);
        bool leftLight = false;
        for (int i = 0; i <= steps; i++)
        {
            float t = steps == 0 ? 0f : i / (float)steps;
            int cx = (int)Math.Floor((x0 + (x1 - x0) * t) / MapEditor.Core.MapDocument.TilePixels);
            int cy = (int)Math.Floor((y0 + (y1 - y0) * t) / MapEditor.Core.MapDocument.TilePixels);
            bool solid = isSolid(cx, cy);
            if (!solid) leftLight = true;
            else if (leftLight) return true;
        }
        return false;
    }
}
