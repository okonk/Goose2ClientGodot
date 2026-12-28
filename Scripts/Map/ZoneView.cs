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
        private List<ZoneEdgeRun> _runs = new();
        private HashSet<(int X, int Y)> _set = new();
        private Dictionary<(int X, int Y), int> _depths = new();
        private List<(int X, int Y)> _tiles = new();
        private ZoneStyle? _style;
        private int _seed;
        private bool _preview;
        private bool _usable = true;
        private float _time;
        private CpuParticles2D? _particles;
        private LavaFloor? _lava;
        private readonly TriangleBatch _batch = new();

        public void Setup(int seed, IReadOnlyCollection<(int X, int Y)> tiles, ZoneLook look)
        {
            _seed = seed;
            _style = look.Style;
            SetTiles(tiles);

            if (_tiles.Count > 0 && _style is { FloorPattern: ZoneFloorPattern.Lava })
            {
                AddChild(_lava = new LavaFloor { Name = "Lava" });
                _lava.Setup(_tiles);
            }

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
            _lava?.StartFade(FadeSeconds);
            var tween = CreateTween();
            tween.TweenProperty(this, "modulate:a", 0f, FadeSeconds);
            tween.TweenCallback(Callable.From(QueueFree));
        }

        private void SetTiles(IEnumerable<(int X, int Y)> tiles)
        {
            _tiles = tiles.ToList();
            _edges = ZoneEdges.Compute(_tiles);
            _runs = ZoneEdges.Runs(_edges);
            _set = _tiles.ToHashSet();
            _depths = ZoneEdges.Depths(_tiles);
            QueueRedraw();
        }

        public override void _Process(double delta)
        {
            if (_preview || _style is null || _lava != null) return;
            if (_style.FloorPulse <= 0f && _style.FloorPattern == ZoneFloorPattern.None && _style.WallHeight <= 0f
                && _style.Sigil == ZoneSigil.None) return;
            _time += (float)delta;
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_style is not { } style || _lava != null) return;

            float pulse = _preview || style.FloorPulse <= 0f
                ? 1f
                : 1f + style.FloorPulse * Mathf.Sin(Mathf.Tau * _time / style.PulseSeconds);
            const float ts = MapCoords.TileSize;

            DrawFloor(style, pulse);
            if (!_preview)
                foreach (var e in _edges)
                    DrawPattern(style, e, new Vector2(e.X * ts, e.Y * ts), pulse);

            DrawSigil(style, pulse);
            DrawDepth(style);
            DrawOutline(style);
            foreach (var e in _edges)
                DrawCorners(style, e, new Vector2(e.X * ts, e.Y * ts));

            if (style.WallHeight > 0f) DrawWalls(style);
            _batch.Flush(this);
        }

        private void DrawSigil(ZoneStyle style, float pulse)
        {
            if (style.Sigil == ZoneSigil.None) return;
            var (centre, radius) = ZoneSigils.Placement(_tiles);
            if (radius <= 0f) return;
            var color = Tint(style.Edge with { A = 0.35f }, 0.75f + 0.25f * pulse);
            ZoneSigils.Draw(_batch, style.Sigil, centre, radius, _time * style.SigilSpin, color);
        }

        private void DrawFloor(ZoneStyle style, float pulse)
        {
            const float ts = MapCoords.TileSize;
            foreach (var (x, y) in _tiles)
            {
                var origin = new Vector2(x * ts, y * ts);
                Quad(origin, origin + new Vector2(ts, 0), origin + new Vector2(ts, ts), origin + new Vector2(0, ts),
                    FloorAt(style, x, y, pulse), FloorAt(style, x + 1, y, pulse),
                    FloorAt(style, x + 1, y + 1, pulse), FloorAt(style, x, y + 1, pulse));
            }
        }

        private Color FloorAt(ZoneStyle style, int vx, int vy, float pulse)
        {
            float sum = 0f;
            for (int dy = -1; dy <= 0; dy++)
                for (int dx = -1; dx <= 0; dx++)
                    sum += _depths.TryGetValue((vx + dx, vy + dy), out var d) ? d : 0;
            float strength = Mathf.Lerp(1.8f, 0.25f, Mathf.Clamp(sum / 4f / 2.5f, 0f, 1f));
            return Tint(style.Floor with { A = style.Floor.A * strength }, pulse);
        }

        private void DrawDepth(ZoneStyle style)
        {
            if (style.Sunken <= 0f && style.Glow <= 0f) return;
            float inset = Inset(style);
            var glow = Tint(style.Edge with { A = 0.2f }, 1f);
            var shadow = Tint(new Color(0f, 0f, 0f, 0.5f), 1f);
            var lip = Tint(new Color(1f, 1f, 1f, 0.18f), 1f);

            foreach (var run in _runs)
            {
                var (a, b, inward) = Baseline(run, inset);
                if (style.Glow > 0f)
                    Band(a, b, inward * style.Glow, glow, glow with { A = 0f });
                if (style.Sunken <= 0f) continue;
                if (run.Side == ZoneSides.Down)
                    _batch.Line(a, b, lip, 1f);
                else
                {
                    float depth = run.Side == ZoneSides.Up ? style.Sunken : style.Sunken * 0.4f;
                    Band(a, b, inward * depth, shadow, shadow with { A = 0f });
                }
            }
        }

        private void DrawOutline(ZoneStyle style)
        {
            bool soft = style.EdgeKind == ZoneEdgeKind.Soft;
            float width = soft ? 1f : style.EdgeWidth;
            var color = Tint(soft ? style.Edge with { A = style.Edge.A * 0.5f } : style.Edge, 1f);

            foreach (var run in _runs)
            {
                var (a, b, inward) = Baseline(run, Inset(style));
                if (style.EdgeKind != ZoneEdgeKind.Rough)
                {
                    _batch.Line(a, b, color, width);
                    continue;
                }

                int pieces = run.Length * 4;
                for (int i = 0; i < pieces; i++)
                {
                    if (RunNoise(run, i) < 0.2f) continue;
                    var jitter = inward * (RunNoise(run, 100 + i) - 0.5f) * 2f;
                    _batch.Line(a.Lerp(b, i / (float)pieces) + jitter, a.Lerp(b, (i + 0.8f) / pieces) + jitter, color, width);
                }
            }
        }

        private void DrawWalls(ZoneStyle style)
        {
            float inset = Inset(style);
            float h = style.WallHeight;
            var lift = new Vector2(0f, -h * 0.5f);

            foreach (var run in _runs)
            {
                var (a, b, _) = Baseline(run, inset);
                if (run.Side is ZoneSides.Up or ZoneSides.Down)
                {
                    int segments = Mathf.Max(1, Mathf.CeilToInt(a.DistanceTo(b) / 8f));
                    for (int i = 0; i < segments; i++)
                    {
                        var p = a.Lerp(b, i / (float)segments);
                        var q = a.Lerp(b, (i + 1) / (float)segments);
                        var cp = WallColor(style, p.X, 0.6f);
                        var cq = WallColor(style, q.X, 0.6f);
                        Quad(p, q, q + lift, p + lift, cp, cq, cq with { A = 0f }, cp with { A = 0f });
                    }
                }

                int streaks = Mathf.Max(1, Mathf.FloorToInt(a.DistanceTo(b) / 7f));
                for (int k = 0; k < streaks; k++)
                {
                    float period = 1.2f + 0.8f * RunNoise(run, 300 + k);
                    float u = Mathf.PosMod(_time / period + RunNoise(run, 400 + k), 1f);
                    var foot = a.Lerp(b, (k + 0.25f + 0.5f * RunNoise(run, 500 + k)) / streaks);
                    var head = foot + new Vector2(0f, -u * h);
                    var tail = head + new Vector2(0f, 7f * (1f - 0.4f * u));
                    var c = Tint(style.Edge with { A = Mathf.Min(1f, style.WallAlpha * 2.2f * (1f - u)) }, 1f);
                    Stripe(tail, head, 1f, c with { A = 0f }, c);
                }
            }

            var pillar = Tint((style.CornerLength > 0f ? style.Corner : style.Edge) with { A = 1f }, 1f) with { A = Mathf.Min(1f, style.WallAlpha * 2.5f) };
            foreach (var e in _edges)
                foreach (var corner in e.OuterCorners)
                {
                    var (p, _, _) = Corner(corner, new Vector2(e.X * MapCoords.TileSize, e.Y * MapCoords.TileSize), MapCoords.TileSize, inset);
                    Stripe(p, p + new Vector2(0f, -h * 1.3f), 1.5f, pillar, pillar with { A = 0f });
                }
        }

        private Color WallColor(ZoneStyle style, float x, float scale)
        {
            float shimmer = 0.75f + 0.25f * Mathf.Sin(_time * 3f - x * 0.15f);
            return Tint(style.Edge with { A = style.WallAlpha * scale * shimmer }, 1f);
        }

        private static float Inset(ZoneStyle style) => 1f + style.EdgeWidth / 2f;

        private (Vector2 A, Vector2 B, Vector2 Inward) Baseline(ZoneEdgeRun run, float inset)
        {
            const float ts = MapCoords.TileSize;
            bool horizontal = run.Side is ZoneSides.Up or ZoneSides.Down;
            var (dx, dy) = horizontal ? (1, 0) : (0, 1);
            float start = _set.Contains((run.X - dx, run.Y - dy)) ? -inset : inset;
            float end = _set.Contains((run.X + dx * run.Length, run.Y + dy * run.Length)) ? inset : -inset;
            float x = run.X * ts, y = run.Y * ts, len = run.Length * ts;
            return run.Side switch
            {
                ZoneSides.Up => (new(x + start, y + inset), new(x + len + end, y + inset), Vector2.Down),
                ZoneSides.Down => (new(x + start, y + ts - inset), new(x + len + end, y + ts - inset), Vector2.Up),
                ZoneSides.Left => (new(x + inset, y + start), new(x + inset, y + len + end), Vector2.Right),
                _ => (new(x + ts - inset, y + start), new(x + ts - inset, y + len + end), Vector2.Left),
            };
        }

        private float RunNoise(ZoneEdgeRun run, int i) => ZoneParticles.Noise(_seed, run.X, run.Y, (int)run.Side * 4096 + i);

        private void Stripe(Vector2 from, Vector2 to, float halfWidth, Color fromColor, Color toColor)
        {
            var side = new Vector2(halfWidth, 0f);
            Quad(from - side, from + side, to + side, to - side, fromColor, fromColor, toColor, toColor);
        }

        private void Band(Vector2 a, Vector2 b, Vector2 offset, Color near, Color far) =>
            Quad(a, b, b + offset, a + offset, near, near, far, far);

        private void Quad(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, Color c0, Color c1, Color c2, Color c3) =>
            _batch.Quad(p0, p1, p2, p3, c0, c1, c2, c3);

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
                    _batch.Line(a, b, color, 1f);
                    _batch.Line(b, d, color, 1f);
                }
            }
            else if (style.FloorPattern == ZoneFloorPattern.Haze)
            {
                for (int c = 0; c < 3; c++)
                {
                    var drift = new Vector2(Mathf.Sin(_time * 0.5f + N(e, c, 0) * Mathf.Tau), Mathf.Cos(_time * 0.4f + N(e, c, 1) * Mathf.Tau)) * 3f;
                    var centre = origin + new Vector2(N(e, c, 2), N(e, c, 3)) * ts + drift;
                    _batch.Circle(centre, 10f + 6f * N(e, c, 4), Tint(style.Floor with { A = style.Floor.A * 0.6f }, pulse));
                }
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
                _batch.Line(p, p + new Vector2(dx * len, 0), color, width);
                _batch.Line(p, p + new Vector2(0, dy * len), color, width);
            }

            foreach (var corner in e.InnerCorners)
            {
                var (p, dx, dy) = Corner(corner, origin, ts, -inset);
                _batch.Line(p, p - new Vector2(dx * len / 2f, 0), color, width);
                _batch.Line(p, p - new Vector2(0, dy * len / 2f), color, width);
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

        private static Curve? GrowCurve(float startScale)
        {
            if (startScale >= 1f) return null;
            var curve = new Curve();
            curve.AddPoint(new Vector2(0f, startScale));
            curve.AddPoint(new Vector2(1f, 1f));
            return curve;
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
                Spread = style.Particle switch { ZoneParticle.Fog => 180f, ZoneParticle.Dust => 60f, ZoneParticle.Ember => 35f, _ => 10f },
                Material = style.Particle is ZoneParticle.Ember or ZoneParticle.Plus
                    ? new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add }
                    : null,
                Gravity = new Vector2(0f, style.ParticleGravity),
                ScaleAmountCurve = GrowCurve(style.ParticleStartScale),
                InitialVelocityMin = speed * 0.7f,
                InitialVelocityMax = speed * 1.3f,
                ColorRamp = ramp,
                Emitting = true,
            };
        }
    }
}
