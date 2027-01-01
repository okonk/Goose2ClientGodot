using System;
using System.Collections.Generic;
using MapEditor.Core;

namespace MapEditor.Rendering;

public static class NightLightMap
{
    public const int MaxSize = 512;
    public const int Downscale = 4;

    public static (int Width, int Height) SizeFor(RenderSize screen)
    {
        double scale = Math.Min(1.0 / Downscale, MaxSize / Math.Max(screen.Width, screen.Height));
        return (Math.Max(1, (int)Math.Ceiling(screen.Width * scale)), Math.Max(1, (int)Math.Ceiling(screen.Height * scale)));
    }

    public static uint[] Build(IReadOnlyList<MapLight> lights, RenderRect world, int width, int height, double darkness, uint tint, double timeSeconds)
    {
        if (width <= 0 || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width));
        }

        double baseR = 1.0 - darkness + (tint >> 24 & 0xFF) / 255.0 * darkness;
        double baseG = 1.0 - darkness + (tint >> 16 & 0xFF) / 255.0 * darkness;
        double baseB = 1.0 - darkness + (tint >> 8 & 0xFF) / 255.0 * darkness;

        var r = new double[width * height];
        var g = new double[width * height];
        var b = new double[width * height];
        Array.Fill(r, baseR);
        Array.Fill(g, baseG);
        Array.Fill(b, baseB);

        double cellWidth = world.Width / width;
        double cellHeight = world.Height / height;
        for (int i = 0; i < lights.Count; i++)
        {
            MapLight light = lights[i];
            if ((light.Flags & MapLightFlags.StartsOff) != 0 || light.Radius == 0)
            {
                continue;
            }

            double energy = MapLightMath.Energy(light, darkness, timeSeconds, i);
            if (energy <= 0)
            {
                continue;
            }

            double lr = (light.Color >> 24 & 0xFF) / 255.0 * energy;
            double lg = (light.Color >> 16 & 0xFF) / 255.0 * energy;
            double lb = (light.Color >> 8 & 0xFF) / 255.0 * energy;
            double reach = light.Radius * MapLightMath.Reach;
            double rotation = MapLightMath.Rotation(MapLightMath.Seed(light));
            int minX = Math.Max(0, (int)Math.Floor((light.X - reach - world.X) / cellWidth));
            int maxX = Math.Min(width - 1, (int)Math.Ceiling((light.X + reach - world.X) / cellWidth));
            int minY = Math.Max(0, (int)Math.Floor((light.Y - reach - world.Y) / cellHeight));
            int maxY = Math.Min(height - 1, (int)Math.Ceiling((light.Y + reach - world.Y) / cellHeight));
            for (int py = minY; py <= maxY; py++)
            {
                double dy = world.Y + (py + 0.5) * cellHeight - light.Y;
                for (int px = minX; px <= maxX; px++)
                {
                    double dx = world.X + (px + 0.5) * cellWidth - light.X;
                    double falloff = MapLightMath.Falloff(Math.Sqrt(dx * dx + dy * dy) / light.Radius, Math.Atan2(dy, dx) - rotation);
                    if (falloff <= 0)
                    {
                        continue;
                    }

                    int index = py * width + px;
                    r[index] += lr * falloff;
                    g[index] += lg * falloff;
                    b[index] += lb * falloff;
                }
            }
        }

        var pixels = new uint[width * height];
        for (int i = 0; i < pixels.Length; i++)
        {
            double scale = 1.0 / Math.Max(1.0, Math.Max(r[i], Math.Max(g[i], b[i])));
            pixels[i] = 0xFF000000u | (ToByte(r[i] * scale) << 16) | (ToByte(g[i] * scale) << 8) | ToByte(b[i] * scale);
        }

        return pixels;
    }

    private static uint ToByte(double value) => (uint)Math.Round(Math.Clamp(value, 0.0, 1.0) * 255.0);
}
