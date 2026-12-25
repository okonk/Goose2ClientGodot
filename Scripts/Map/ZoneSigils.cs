using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Goose2Client.Map
{
    public enum ZoneSigil { None, Cross, Runes, Swirl, Cracks }

    public static class ZoneSigils
    {
        public const float RadiusFraction = 0.21f;
        private const int RuneCount = 12;

        public static (Vector2 Centre, float Radius) Placement(IReadOnlyCollection<(int X, int Y)> tiles)
        {
            if (tiles.Count == 0) return (Vector2.Zero, 0f);
            int minX = tiles.Min(t => t.X), maxX = tiles.Max(t => t.X);
            int minY = tiles.Min(t => t.Y), maxY = tiles.Max(t => t.Y);
            int narrow = Mathf.Min(maxX - minX + 1, maxY - minY + 1);
            const float ts = MapCoords.TileSize;
            var centre = new Vector2((minX + maxX + 1) / 2f * ts, (minY + maxY + 1) / 2f * ts);
            return (centre, narrow < 3 ? 0f : narrow * ts * RadiusFraction);
        }

        public static void Draw(TriangleBatch c, ZoneSigil kind, Vector2 centre, float r, float angle, Color color)
        {
            switch (kind)
            {
                case ZoneSigil.Cross: Cross(c, centre, r, angle, color); break;
                case ZoneSigil.Runes: Runes(c, centre, r, angle, color); break;
                case ZoneSigil.Swirl: Swirl(c, centre, r, angle, color); break;
                case ZoneSigil.Cracks: Cracks(c, centre, r, color); break;
            }
        }

        private static void Cross(TriangleBatch c, Vector2 centre, float r, float angle, Color color)
        {
            c.SmoothArc(centre, r, 0f, Mathf.Tau, 64, color, 1.5f);
            c.SmoothArc(centre, r * 0.84f, 0f, Mathf.Tau, 64, color with { A = color.A * 0.6f }, 1f);
            for (int i = 0; i < 24; i++)
            {
                var dir = Vector2.FromAngle(angle + i * Mathf.Tau / 24f);
                float inner = i % 2 == 0 ? 0.86f : 0.92f;
                c.SmoothLine(centre + dir * r * inner, centre + dir * r * 0.98f, color, 1f);
            }

            float arm = r * 0.42f, half = r * 0.12f;
            var fill = color with { A = color.A * 0.35f };
            Box(c, centre, new Vector2(half, arm), fill);
            Box(c, centre, new Vector2(arm, half), fill);
            c.SmoothPolyline(new[]
            {
                centre + new Vector2(-half, -arm), centre + new Vector2(half, -arm), centre + new Vector2(half, -half),
                centre + new Vector2(arm, -half), centre + new Vector2(arm, half), centre + new Vector2(half, half),
                centre + new Vector2(half, arm), centre + new Vector2(-half, arm), centre + new Vector2(-half, half),
                centre + new Vector2(-arm, half), centre + new Vector2(-arm, -half), centre + new Vector2(-half, -half),
                centre + new Vector2(-half, -arm),
            }, color, 1.5f);
        }

        private static void Box(TriangleBatch c, Vector2 centre, Vector2 half, Color color)
        {
            var other = half with { X = -half.X };
            c.Quad(centre - half, centre - other, centre + half, centre + other, color, color, color, color);
        }

        private static void Runes(TriangleBatch c, Vector2 centre, float r, float angle, Color color)
        {
            c.SmoothArc(centre, r, 0f, Mathf.Tau, 64, color, 1.5f);
            c.SmoothArc(centre, r * 0.78f, 0f, Mathf.Tau, 64, color, 1f);

            float size = r * 0.07f;
            for (int i = 0; i < RuneCount; i++)
            {
                var at = Vector2.FromAngle(i * Mathf.Tau / RuneCount) * r * 0.89f;
                for (int s = 0; s < 3; s++)
                {
                    var a = GridPoint(i, s * 2) * size;
                    var b = GridPoint(i, s * 2 + 1) * size;
                    if (a != b) c.SmoothLine(centre + (at + a).Rotated(angle), centre + (at + b).Rotated(angle), color, 1f);
                }
            }

            for (int t = 0; t < 2; t++)
            {
                var pts = Enumerable.Range(0, 4)
                    .Select(k => centre + Vector2.FromAngle(t * Mathf.Pi / 3f - Mathf.Pi / 2f + k * Mathf.Tau / 3f - angle * 1.5f) * r * 0.66f)
                    .ToArray();
                c.SmoothPolyline(pts, color with { A = color.A * 0.8f }, 1f);
            }
            c.SmoothArc(centre, r * 0.2f, 0f, Mathf.Tau, 32, color, 1f);
        }

        private static Vector2 GridPoint(int rune, int i) => new(
            Mathf.Round(ZoneParticles.Noise(7, rune, i, 0) * 2f) - 1f,
            Mathf.Round(ZoneParticles.Noise(7, rune, i, 1) * 2f) - 1f);

        private static void Swirl(TriangleBatch c, Vector2 centre, float r, float angle, Color color)
        {
            const int steps = 24;
            for (int arm = 0; arm < 3; arm++)
                for (int i = 0; i < steps; i++)
                {
                    float t0 = i / (float)steps, t1 = (i + 1) / (float)steps;
                    var a = centre + Vector2.FromAngle(angle + arm * Mathf.Tau / 3f + t0 * Mathf.Pi * 2.5f) * r * t0;
                    var b = centre + Vector2.FromAngle(angle + arm * Mathf.Tau / 3f + t1 * Mathf.Pi * 2.5f) * r * t1;
                    c.SmoothLine(a, b, color with { A = color.A * Mathf.Sin(t0 * Mathf.Pi) }, 1f + 2f * t0);
                }
        }

        private static void Cracks(TriangleBatch c, Vector2 centre, float r, Color color)
        {
            foreach (var (ring, k) in new[] { (0.4f, 0), (0.7f, 1), (1f, 2) })
                for (int s = 0; s < 8; s++)
                {
                    if (ZoneParticles.Noise(11, k, s, 0) < 0.3f) continue;
                    float start = s * Mathf.Tau / 8f + 0.1f;
                    c.SmoothArc(centre, r * ring, start, start + Mathf.Tau / 8f * 0.7f, 8, color with { A = color.A * 0.7f }, 1f);
                }

            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.Tau / 8f + ZoneParticles.Noise(11, i, 0, 1) * 0.4f;
                var prev = centre + Vector2.FromAngle(a) * r * 0.12f;
                for (int s = 1; s <= 5; s++)
                {
                    float jitter = (ZoneParticles.Noise(11, i, s, 2) - 0.5f) * 0.5f;
                    var next = centre + Vector2.FromAngle(a + jitter / s) * r * (0.12f + 0.88f * s / 5f);
                    c.SmoothLine(prev, next, color, 1.5f - s * 0.15f);
                    prev = next;
                }
            }
        }
    }
}
