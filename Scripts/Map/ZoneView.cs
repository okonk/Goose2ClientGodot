using System.Collections.Generic;
using System.Linq;
using Godot;
using Goose2Client.Overlays;

namespace Goose2Client.Map
{
    public partial class ZoneView : Node2D
    {
        public const float FadeSeconds = 0.3f;

        private List<ZoneTileEdges> _edges = new();
        private List<(int X, int Y)> _tiles = new();
        private ZoneStyle? _style;
        private int _seed;
        private bool _preview;
        private bool _usable = true;
        private float _time;
        private CpuParticles2D? _particles;

        public void Setup(int seed, IReadOnlyCollection<(int X, int Y)> tiles, ZoneLook look)
        {
            _seed = seed;
            _style = look.Style;
            SetTiles(tiles);

            if (look.TileAnimation != 0)
                foreach (var (x, y) in _tiles)
                {
                    var s = new SpellAnimation { Name = $"Tile({x},{y})" };
                    AddChild(s);
                    if (!s.Setup(look.TileAnimation, new Vector2(0, -MapCoords.TileSize / 2f), loop: true)) { s.QueueFree(); continue; }
                    s.Position = MapCoords.TileBottomCenter(x, y);
                }

            if (_tiles.Count > 0 && _style is { Particle: not ZoneParticle.None } style)
                AddChild(_particles = CreateParticles(style));
        }

        public void SetPreview(List<(int X, int Y)> tiles, ZoneStyle style, bool usable)
        {
            if (_preview && _style == style && _usable == usable && _tiles.SequenceEqual(tiles)) return;
            _preview = true;
            _style = style;
            _usable = usable;
            SetTiles(tiles);
        }

        public void FadeIn()
        {
            Modulate = Modulate with { A = 0f };
            CreateTween().TweenProperty(this, "modulate:a", 1f, FadeSeconds);
        }

        public void FadeOutAndFree()
        {
            if (_particles != null) _particles.Emitting = false;
            var tween = CreateTween();
            tween.TweenProperty(this, "modulate:a", 0f, FadeSeconds);
            tween.TweenCallback(Callable.From(QueueFree));
        }

        private void SetTiles(IEnumerable<(int X, int Y)> tiles)
        {
            _tiles = tiles.ToList();
            _edges = ZoneEdges.Compute(_tiles);
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (_preview || _style is null) return;
            if (_style.FloorPulse <= 0f && _style.FloorPattern == ZoneFloorPattern.None) return;
            _time += (float)delta;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_style is not { } style) return;

            float pulse = _preview || style.FloorPulse <= 0f
                ? 1f
                : 1f + style.FloorPulse * Mathf.Sin(Mathf.Tau * _time / style.PulseSeconds);
            const float ts = MapCoords.TileSize;

            foreach (var e in _edges)
            {
                var origin = new Vector2(e.X * ts, e.Y * ts);
                DrawRect(new Rect2(origin, new Vector2(ts, ts)), Tint(style.Floor, pulse));
                if (!_preview) DrawPattern(style, e, origin, pulse);
            }

            foreach (var e in _edges)
            {
                var origin = new Vector2(e.X * ts, e.Y * ts);
                DrawEdges(style, e, origin);
                DrawCorners(style, e, origin);
            }
        }

        private void DrawPattern(ZoneStyle style, ZoneTileEdges e, Vector2 origin, float pulse)
        {
            const float ts = MapCoords.TileSize;
            if (style.FloorPattern == ZoneFloorPattern.Cracks)
            {
                var color = Tint(style.Edge with { A = 0.45f }, pulse);
                for (int c = 0; c < 2; c++)
                {
                    var a = origin + new Vector2(N(e, c, 0), N(e, c, 1)) * ts;
                    var b = a + new Vector2(N(e, c, 2) - 0.5f, N(e, c, 3) - 0.5f) * ts * 0.5f;
                    var d = b + new Vector2(N(e, c, 4) - 0.5f, N(e, c, 5) - 0.5f) * ts * 0.4f;
                    DrawLine(a, b, color, 1f);
                    DrawLine(b, d, color, 1f);
                }
            }
            else if (style.FloorPattern == ZoneFloorPattern.Haze)
            {
                for (int c = 0; c < 3; c++)
                {
                    var drift = new Vector2(Mathf.Sin(_time * 0.5f + N(e, c, 0) * Mathf.Tau), Mathf.Cos(_time * 0.4f + N(e, c, 1) * Mathf.Tau)) * 3f;
                    var centre = origin + new Vector2(N(e, c, 2), N(e, c, 3)) * ts + drift;
                    DrawCircle(centre, 10f + 6f * N(e, c, 4), Tint(style.Floor with { A = style.Floor.A * 0.6f }, pulse));
                }
            }
        }

        private void DrawEdges(ZoneStyle style, ZoneTileEdges e, Vector2 origin)
        {
            const float ts = MapCoords.TileSize;
            float width = style.EdgeKind == ZoneEdgeKind.Soft ? 1f : style.EdgeWidth;
            float inset = 1f + width / 2f;
            var color = Tint(style.EdgeKind == ZoneEdgeKind.Soft ? style.Edge with { A = style.Edge.A * 0.5f } : style.Edge, 1f);

            var tl = origin + new Vector2(inset, inset);
            var tr = origin + new Vector2(ts - inset, inset);
            var br = origin + new Vector2(ts - inset, ts - inset);
            var bl = origin + new Vector2(inset, ts - inset);

            if (e.Open.HasFlag(ZoneSides.Up)) Side(style, e, 0, tl, tr, color, width);
            if (e.Open.HasFlag(ZoneSides.Right)) Side(style, e, 1, tr, br, color, width);
            if (e.Open.HasFlag(ZoneSides.Down)) Side(style, e, 2, bl, br, color, width);
            if (e.Open.HasFlag(ZoneSides.Left)) Side(style, e, 3, tl, bl, color, width);
        }

        private void Side(ZoneStyle style, ZoneTileEdges e, int side, Vector2 a, Vector2 b, Color color, float width)
        {
            if (style.EdgeKind != ZoneEdgeKind.Rough)
            {
                DrawLine(a, b, color, width);
                return;
            }

            var normal = (b - a).Orthogonal().Normalized();
            for (int i = 0; i < 4; i++)
            {
                if (N(e, side, 10 + i) < 0.2f) continue;
                var p = a.Lerp(b, i / 4f);
                var q = a.Lerp(b, (i + 0.8f) / 4f);
                var jitter = normal * (N(e, side, 20 + i) - 0.5f) * 2f;
                DrawLine(p + jitter, q + jitter, color, width);
            }
        }

        private void DrawCorners(ZoneStyle style, ZoneTileEdges e, Vector2 origin)
        {
            if (style.CornerLength <= 0f) return;
            const float ts = MapCoords.TileSize;
            float inset = 1f + style.EdgeWidth / 2f;
            float len = style.CornerLength;
            var color = Tint(style.Corner, 1f);
            float width = style.EdgeWidth + 1f;

            foreach (var corner in e.OuterCorners)
            {
                var (p, dx, dy) = Corner(corner, origin, ts, inset);
                DrawLine(p, p + new Vector2(dx * len, 0), color, width);
                DrawLine(p, p + new Vector2(0, dy * len), color, width);
            }

            foreach (var corner in e.InnerCorners)
            {
                var (p, dx, dy) = Corner(corner, origin, ts, -inset);
                DrawLine(p, p - new Vector2(dx * len / 2f, 0), color, width);
                DrawLine(p, p - new Vector2(0, dy * len / 2f), color, width);
            }
        }

        private static (Vector2 Point, float Dx, float Dy) Corner(ZoneCorner corner, Vector2 origin, float ts, float inset) => corner switch
        {
            ZoneCorner.TopLeft => (origin + new Vector2(inset, inset), 1f, 1f),
            ZoneCorner.TopRight => (origin + new Vector2(ts - inset, inset), -1f, 1f),
            ZoneCorner.BottomRight => (origin + new Vector2(ts - inset, ts - inset), -1f, -1f),
            _ => (origin + new Vector2(inset, ts - inset), 1f, -1f),
        };

        private float N(ZoneTileEdges e, int a, int b) => ZoneParticles.Noise(_seed, e.X, e.Y, a * 64 + b);

        private Color Tint(Color c, float pulse)
        {
            var a = Mathf.Clamp(c.A * pulse, 0f, 1f);
            if (_usable) return c with { A = a };
            float grey = (c.R + c.G + c.B) / 3f;
            return new Color(grey, grey, grey, a * 0.5f);
        }

        private CpuParticles2D CreateParticles(ZoneStyle style)
        {
            var ramp = new Gradient();
            ramp.SetColor(0, style.ParticleColor);
            ramp.SetColor(1, style.ParticleColor with { A = 0f });

            bool fog = style.Particle == ZoneParticle.Fog;
            float speed = fog ? 4f : style.ParticleRise / style.ParticleLifetime;

            return new CpuParticles2D
            {
                Name = "Particles",
                Amount = ZoneParticles.Amount(style, _tiles.Count),
                Lifetime = style.ParticleLifetime,
                Preprocess = style.ParticleLifetime,
                Texture = ZoneParticles.Texture(style.Particle),
                EmissionShape = CpuParticles2D.EmissionShapeEnum.Points,
                EmissionPoints = ZoneParticles.Points(_tiles, _seed),
                Direction = fog ? Vector2.Right : Vector2.Up,
                Spread = style.Particle switch { ZoneParticle.Fog => 180f, ZoneParticle.Dust => 60f, ZoneParticle.Ember => 20f, _ => 10f },
                Gravity = Vector2.Zero,
                InitialVelocityMin = speed * 0.7f,
                InitialVelocityMax = speed * 1.3f,
                ColorRamp = ramp,
                Emitting = true,
            };
        }
    }
}
