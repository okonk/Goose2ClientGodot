using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Goose2Client.Map
{
    public static class ZoneParticles
    {
        public const int PointsPerTile = 4;
        public const int MaxAlive = 60;

        public static Vector2[] Points(IEnumerable<(int X, int Y)> tiles, int seed)
        {
            var rng = new Random(seed);
            var points = new List<Vector2>();
            foreach (var (x, y) in tiles.OrderBy(t => t.Y).ThenBy(t => t.X))
                for (int i = 0; i < PointsPerTile; i++)
                    points.Add(new Vector2(
                        (x + 0.05f + 0.9f * (float)rng.NextDouble()) * MapCoords.TileSize,
                        (y + 0.05f + 0.9f * (float)rng.NextDouble()) * MapCoords.TileSize));
            return points.ToArray();
        }

        public static int Amount(ZoneStyle style, int tiles) =>
            Math.Clamp((int)MathF.Round(style.ParticleRate * tiles * style.ParticleLifetime), 1, MaxAlive);

        public static float Noise(int seed, int x, int y, int i)
        {
            unchecked
            {
                uint h = (uint)seed * 374761393u + (uint)x * 668265263u + (uint)y * 2147483647u + (uint)i * 1274126177u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / (float)0xFFFFFF;
            }
        }

        private static readonly Dictionary<ZoneParticle, Texture2D> Textures = new();

        public static Texture2D Texture(ZoneParticle kind)
        {
            if (Textures.TryGetValue(kind, out var cached)) return cached;
            return Textures[kind] = kind switch
            {
                ZoneParticle.Plus => Build(7, (x, y) => x == 3 || y == 3 ? 1f : 0f),
                ZoneParticle.Ember => Build(2, (_, _) => 1f),
                ZoneParticle.Dust => Soft(4, 1f),
                _ => Soft(24, 0.5f),
            };
        }

        private static Texture2D Soft(int size, float peak)
        {
            float c = (size - 1) / 2f;
            return Build(size, (x, y) =>
                peak * Mathf.Clamp(1f - Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / (c + 0.5f), 0f, 1f));
        }

        private static Texture2D Build(int size, Func<int, int, float> alpha)
        {
            var image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    image.SetPixel(x, y, new Color(1f, 1f, 1f, alpha(x, y)));
            return ImageTexture.CreateFromImage(image);
        }
    }
}
