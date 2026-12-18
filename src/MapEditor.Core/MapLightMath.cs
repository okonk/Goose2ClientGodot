using System;
using System.Linq;

namespace MapEditor.Core;

public static class MapLightMath
{
    private static readonly (int Frequency, double Amplitude, double Phase)[] EdgeWobble =
    {
        (2, 0.05, 0.6), (3, 0.04, 2.1), (5, 0.025, 4.0), (7, 0.015, 5.3),
    };

    public const double Reach = 1.7;
    private const double TailSoftness = 5.0;

    private static readonly double EdgeWobbleMax = 1.0 + EdgeWobble.Sum(w => w.Amplitude);

    // Must match tools/gen-light-gradient.py, which bakes this into Assets/Textures/light_gradient.png.
    public static double Falloff(double fraction, double angle)
    {
        double x = Math.Max(0.0, fraction) / (Reach * EdgeScale(angle));
        if (x >= 1.0)
        {
            return 0.0;
        }

        double w = 1.0 - x * x;
        return w * w / (1.0 + TailSoftness * x * x);
    }

    public static double EdgeScale(double angle)
    {
        double scale = 1.0;
        foreach ((int frequency, double amplitude, double phase) in EdgeWobble)
        {
            scale += amplitude * Math.Sin(frequency * angle + phase);
        }

        return scale / EdgeWobbleMax;
    }

    public static int Seed(MapLight light) => unchecked(light.X * 73856093 ^ light.Y * 19349663);

    public static double Rotation(int seed)
        => unchecked((uint)seed * 2654435761u) / 4294967296.0 * 2.0 * Math.PI;

    public static double Energy(MapLight light, double darkness, double timeSeconds, int index)
    {
        double intensity = light.Intensity / 255.0;
        if ((light.Flags & MapLightFlags.NightOnly) != 0)
        {
            intensity *= darkness;
        }

        return intensity * FlickerFactor(light, timeSeconds, index);
    }

    public static double FlickerFactor(MapLight light, double timeSeconds, int index)
    {
        return FlickerFactor(light.Flicker / 255.0, timeSeconds, index);
    }

    public static double FlickerFactor(double flicker, double timeSeconds, int seed)
    {
        if (flicker <= 0)
        {
            return 1.0;
        }

        double noise = 0.6 * Math.Sin(timeSeconds * 7.3 + seed * 1.7)
            + 0.4 * Math.Sin(timeSeconds * 13.1 + seed * 4.3);
        return 1.0 + flicker * noise * 0.5;
    }
}
