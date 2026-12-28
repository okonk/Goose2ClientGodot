using System;
using System.Collections.Generic;
using Godot;

namespace Goose2Client.Map
{
    public enum ZoneFloorPattern { None, Cracks, Haze, Lava }

    public enum ZoneEdgeKind { Solid, Rough, Soft }

    public enum ZoneParticle { None, Plus, Dust, Ember, Fog }

    public sealed record ZoneStyle
    {
        public Color Floor { get; init; }
        public float FloorPulse { get; init; }
        public float PulseSeconds { get; init; } = 1f;
        public ZoneFloorPattern FloorPattern { get; init; }
        public Color Edge { get; init; }
        public float EdgeWidth { get; init; } = 1f;
        public ZoneEdgeKind EdgeKind { get; init; }
        public Color Corner { get; init; }
        public float CornerLength { get; init; }
        public ZoneParticle Particle { get; init; }
        public Color ParticleColor { get; init; }
        public float ParticleRate { get; init; }
        public float ParticleLifetime { get; init; } = 1f;
        public float ParticleRise { get; init; }
        public float ParticleGravity { get; init; }
        public float ParticleStartScale { get; init; } = 1f;
        public float WallHeight { get; init; }
        public float WallAlpha { get; init; } = 0.35f;
        public float Glow { get; init; }
        public float Sunken { get; init; }
        public ZoneSigil Sigil { get; init; }
        public float SigilSpin { get; init; }
        public int TileAnimation { get; init; }
    }

    public readonly record struct ZoneLook(ZoneStyle? Style, int TileAnimation);

    public static class ZoneStyles
    {
        public static readonly ZoneStyle Default = new()
        {
            Floor = new Color(1f, 1f, 1f, 0.06f),
            Edge = new Color(1f, 1f, 1f, 0.5f), EdgeWidth = 1f, EdgeKind = ZoneEdgeKind.Solid,
        };

        private static readonly Dictionary<string, ZoneStyle> Named = new(StringComparer.OrdinalIgnoreCase)
        {
            ["heal"] = new()
            {
                Floor = new Color(0.25f, 0.85f, 0.35f, 0.14f), FloorPulse = 0.3f, PulseSeconds = 2f,
                Edge = new Color(0.45f, 1f, 0.55f, 0.4f), EdgeWidth = 1f, EdgeKind = ZoneEdgeKind.Solid,
                Corner = new Color(0.7f, 1f, 0.75f, 0.55f), CornerLength = 4f,
                Particle = ZoneParticle.Plus, ParticleColor = new Color(0.4f, 1f, 0.5f),
                ParticleRate = 0.4f, ParticleLifetime = 1.2f, ParticleRise = 18f, ParticleStartScale = 0.5f,
                WallHeight = 18f, WallAlpha = 0.35f, Glow = 6f,
                Sigil = ZoneSigil.Cross, SigilSpin = 0.3f,
            },
            ["earthquake"] = new()
            {
                Floor = new Color(0.35f, 0.24f, 0.14f, 0.22f), FloorPulse = 0.15f, PulseSeconds = 0.6f,
                FloorPattern = ZoneFloorPattern.Cracks,
                Edge = new Color(0.6f, 0.45f, 0.3f, 0.45f), EdgeWidth = 1.5f, EdgeKind = ZoneEdgeKind.Rough,
                Particle = ZoneParticle.Dust, ParticleColor = new Color(0.65f, 0.52f, 0.38f),
                ParticleRate = 0.3f, ParticleLifetime = 0.8f, ParticleRise = 30f, ParticleGravity = 90f,
                Sunken = 8f,
                Sigil = ZoneSigil.Cracks,
            },
            ["empower"] = new()
            {
                Floor = new Color(0.8f, 0.12f, 0.15f, 0.14f), FloorPulse = 0.35f, PulseSeconds = 1.5f,
                Edge = new Color(1f, 0.3f, 0.3f, 0.4f), EdgeWidth = 1f, EdgeKind = ZoneEdgeKind.Solid,
                Corner = new Color(1f, 0.5f, 0.25f, 0.55f), CornerLength = 4f,
                Particle = ZoneParticle.Ember, ParticleColor = new Color(1f, 0.55f, 0.2f),
                ParticleRate = 0.9f, ParticleLifetime = 0.9f, ParticleRise = 24f, ParticleStartScale = 0.6f,
                WallHeight = 22f, WallAlpha = 0.4f, Glow = 6f,
                Sigil = ZoneSigil.Runes, SigilSpin = 0.4f,
            },
            ["poison"] = new()
            {
                Floor = new Color(0.6f, 0.75f, 0.15f, 0.12f), FloorPulse = 0.25f, PulseSeconds = 3f,
                FloorPattern = ZoneFloorPattern.Haze,
                Edge = new Color(0.7f, 0.85f, 0.25f, 0.6f), EdgeWidth = 1f, EdgeKind = ZoneEdgeKind.Soft,
                Particle = ZoneParticle.Fog, ParticleColor = new Color(0.65f, 0.8f, 0.2f, 0.5f),
                ParticleRate = 0.15f, ParticleLifetime = 3f, ParticleRise = 0f, ParticleStartScale = 0.6f,
                Glow = 8f,
                Sigil = ZoneSigil.Swirl, SigilSpin = 0.25f,
            },
            ["lava"] = new()
            {
                Floor = new Color(1f, 0.35f, 0.05f, 0.4f),
                FloorPattern = ZoneFloorPattern.Lava,
                Edge = new Color(1f, 0.55f, 0.15f, 0.7f), EdgeWidth = 1.5f, EdgeKind = ZoneEdgeKind.Rough,
                Particle = ZoneParticle.Ember, ParticleColor = new Color(1f, 0.6f, 0.2f),
                ParticleRate = 0.8f, ParticleLifetime = 1.2f, ParticleRise = 30f, ParticleStartScale = 0.5f,
            },
        };

        public static ZoneStyle? Get(string? name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return Named.TryGetValue(name, out var style) ? style : Default;
        }

        public static ZoneLook Resolve(string? styleName, int packetAnimation)
        {
            var style = Get(styleName);
            if (style is null) return packetAnimation != 0 ? new(null, packetAnimation) : new(Default, 0);
            return new(style, style.TileAnimation != 0 ? style.TileAnimation : packetAnimation);
        }
    }
}
