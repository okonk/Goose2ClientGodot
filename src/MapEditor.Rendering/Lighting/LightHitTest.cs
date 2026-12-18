using System;
using System.Collections.Generic;
using MapEditor.Core;

namespace MapEditor.Rendering;

public static class LightHitTest
{
    public static int? FindLightAt(IReadOnlyList<MapLight> lights, RenderPoint world, double tolerance)
    {
        int? best = null;
        double bestDistance = double.MaxValue;
        for (int i = 0; i < lights.Count; i++)
        {
            double distance = Distance(lights[i], world);
            if (distance <= tolerance && distance <= bestDistance)
            {
                best = i;
                bestDistance = distance;
            }
        }

        return best;
    }

    public static bool IsOnRing(MapLight light, RenderPoint world, double tolerance)
        => Math.Abs(Distance(light, world) - light.Radius) <= tolerance;

    public static (int X, int Y) Snap(RenderPoint world, int step)
        => ((int)Math.Round(world.X / step, MidpointRounding.AwayFromZero) * step,
            (int)Math.Round(world.Y / step, MidpointRounding.AwayFromZero) * step);

    private static double Distance(MapLight light, RenderPoint world)
    {
        double dx = world.X - light.X;
        double dy = world.Y - light.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
