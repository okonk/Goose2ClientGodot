using System.Linq;
using Godot;

namespace Goose2Client.Map;

public sealed record SnowStyle(SnowStyle.Layer[] Layers, float WindX, float Spread, float SwayPeriod, SnowStyle.Vortex? Swirl = null)
{
    public readonly record struct Layer(string Name, int Amount, float Speed, float Alpha, float Sway, string[] Flakes);

    public readonly record struct Vortex(float Strength, float Scale, float Evolve, float Drift, float Gust, float LifetimeMargin, float Haze);

    public static readonly SnowStyle Gentle = new(
    [
        new("Far", 260, 20f, 0.7f, 5f, [SnowEffect.Dot]),
        new("Mid", 200, 34f, 0.9f, 9f, [SnowEffect.Dot, SnowEffect.Plus, SnowEffect.Blob]),
        new("Near", 60, 55f, 1f, 14f, [SnowEffect.Blob, SnowEffect.Star, SnowEffect.BigStar, SnowEffect.BigBlob]),
    ], WindX: 0.22f, Spread: 12f, SwayPeriod: 3.5f);

    // Amounts are spread over an emitter widened by the wind drift, so less than half land on screen.
    public static readonly SnowStyle Blizzard = new(
    [
        new("Far", 2200, 70f, 0.6f, 12f, [SnowEffect.Dot]),
        new("Mid", 1700, 120f, 0.85f, 20f, [SnowEffect.Dot, SnowEffect.Plus, SnowEffect.Blob]),
        new("Near", 500, 190f, 1f, 30f, [SnowEffect.Blob, SnowEffect.Star, SnowEffect.BigStar, SnowEffect.BigBlob]),
    ], WindX: 1.3f, Spread: 20f, SwayPeriod: 1.6f,
        Swirl: new(Strength: 0.9f, Scale: 90f, Evolve: 0.25f, Drift: 0.5f, Gust: 0.35f, LifetimeMargin: 1.5f, Haze: 0.22f));
}

public partial class SnowEffect : Node2D
{
    internal const string Dot = "##\n##";
    internal const string Plus = ".#.\n###\n.#.";
    internal const string Blob = ".##.\n####\n####\n.##.";
    internal const string Star = "#.#\n.#.\n#.#";
    internal const string BigStar = "..#..\n#.#.#\n.###.\n#.#.#\n..#..";
    internal const string BigBlob = ".###.\n#####\n#####\n#####\n.###.";
    private static readonly Color Rim = new(0.7f, 0.72f, 0.98f, 0.85f);

    private const float BaseArea = 640f * 360f;

    // Nearest-filtered flakes at fractional positions drop or double pixel columns as they move,
    // so each flake's centre is snapped to a whole canvas pixel before drawing.
    private const string FlakeShaderCode = $$"""
        shader_type canvas_item;
        render_mode skip_vertex_transform;
        uniform int frames = 1;
        varying vec4 tint;
        varying vec2 world;
        {{WeatherShelter.ShaderCode}}

        void vertex() {
            VERTEX.x /= float(frames);
            vec2 origin = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xy;
            vec2 onCanvas = (CANVAS_MATRIX * vec4(origin, 0.0, 1.0)).xy;
            VERTEX = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy + (round(onCanvas) - onCanvas);
            world = VERTEX;
            int frame = clamp(int(float(frames) * INSTANCE_CUSTOM.z), 0, frames - 1);
            UV.x = (UV.x + float(frame)) / float(frames);
            tint = COLOR;
        }

        void fragment() {
            ivec2 size = textureSize(TEXTURE, 0);
            ivec2 texel = clamp(ivec2(floor(UV * vec2(size))), ivec2(0), size - ivec2(1));
            COLOR = texelFetch(TEXTURE, texel, 0) * tint;
            COLOR.a *= 1.0 - sheltered(world);
        }
        """;

    private static Shader? _flakeShader;

    // Velocity is the wind plus the curl of a drifting noise field, so flakes loop around eddies
    // that blow through with the storm. CUSTOM.z feeds the flake shader's frame pick.
    private const string SwirlShaderCode = """
        shader_type particles;
        uniform vec2 box_extents;
        uniform vec2 wind;
        uniform float alpha;
        uniform float swirl_strength;
        uniform float swirl_scale;
        uniform vec2 swirl_drift;
        uniform float swirl_evolve;
        uniform float gust;

        float hash(uint n) {
            n = (n << 13u) ^ n;
            n = n * (n * n * 15731u + 789221u) + 1376312589u;
            return float(n & 0x7fffffffu) / float(0x7fffffff);
        }

        vec3 grad(vec3 p) {
            uvec3 q = uvec3(ivec3(p) + 65536);
            uint n = q.x * 1597334677u ^ q.y * 3812015801u ^ q.z * 2798796415u;
            return vec3(hash(n), hash(n + 1u), hash(n + 2u)) * 2.0 - 1.0;
        }

        float noise(vec3 p) {
            vec3 i = floor(p);
            vec3 f = fract(p);
            vec3 u = f * f * (3.0 - 2.0 * f);
            float n000 = dot(grad(i), f);
            float n100 = dot(grad(i + vec3(1, 0, 0)), f - vec3(1, 0, 0));
            float n010 = dot(grad(i + vec3(0, 1, 0)), f - vec3(0, 1, 0));
            float n110 = dot(grad(i + vec3(1, 1, 0)), f - vec3(1, 1, 0));
            float n001 = dot(grad(i + vec3(0, 0, 1)), f - vec3(0, 0, 1));
            float n101 = dot(grad(i + vec3(1, 0, 1)), f - vec3(1, 0, 1));
            float n011 = dot(grad(i + vec3(0, 1, 1)), f - vec3(0, 1, 1));
            float n111 = dot(grad(i + vec3(1, 1, 1)), f - vec3(1, 1, 1));
            return mix(mix(mix(n000, n100, u.x), mix(n010, n110, u.x), u.y),
                       mix(mix(n001, n101, u.x), mix(n011, n111, u.x), u.y), u.z);
        }

        float stream(vec2 p, float t) {
            return noise(vec3(p, t)) + 0.5 * noise(vec3(p * 2.03 + 17.0, t * 1.4));
        }

        vec2 curl(vec2 p, float t) {
            const float e = 0.05;
            float dx = stream(p + vec2(e, 0.0), t) - stream(p - vec2(e, 0.0), t);
            float dy = stream(p + vec2(0.0, e), t) - stream(p - vec2(0.0, e), t);
            return vec2(dy, -dx) / (2.0 * e);
        }

        void start() {
            uint seed = RANDOM_SEED * 747796405u + INDEX * 2891336453u + NUMBER * 277803737u;
            if (RESTART_POSITION) {
                vec2 offset = (vec2(hash(seed), hash(seed + 1u)) * 2.0 - 1.0) * box_extents;
                TRANSFORM = EMISSION_TRANSFORM * mat4(vec4(1, 0, 0, 0), vec4(0, 1, 0, 0), vec4(0, 0, 1, 0), vec4(offset, 0, 1));
            }
            if (RESTART_CUSTOM)
                CUSTOM = vec4(0.85 + 0.3 * hash(seed + 2u), 0.0, hash(seed + 3u), LIFETIME);
            if (RESTART_COLOR)
                COLOR = vec4(1.0, 1.0, 1.0, alpha);
            if (RESTART_VELOCITY)
                VELOCITY = vec3(wind * CUSTOM.x, 0.0);
        }

        void process() {
            vec2 p = TRANSFORM[3].xy;
            vec2 q = (p - swirl_drift * TIME) / swirl_scale;
            float g = 1.0 + gust * sin(TIME * 0.9 + p.x * 0.006) * sin(TIME * 0.37 + p.y * 0.004);
            VELOCITY = vec3(wind * CUSTOM.x * g + curl(q, TIME * swirl_evolve) * swirl_strength, 0.0);
            CUSTOM.y += DELTA / LIFETIME;
        }
        """;

    private static Shader? _swirlShader;

    private const string HazeShaderCode = $$"""
        shader_type canvas_item;
        uniform vec2 size;
        uniform vec2 wind;
        uniform float strength = 0.0;
        uniform float max_alpha;
        varying vec2 world;
        {{WeatherShelter.ShaderCode}}

        void vertex() {
            world = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
        }

        float hash(vec2 p) {
            uvec2 q = uvec2(ivec2(p) + 65536);
            uint n = q.x * 1597334677u ^ q.y * 3812015801u;
            n = (n ^ (n >> 16u)) * 2246822519u;
            n ^= n >> 13u;
            return float(n) / 4294967295.0;
        }

        float noise(vec2 p) {
            vec2 i = floor(p);
            vec2 f = fract(p);
            vec2 u = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), u.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), u.x), u.y);
        }

        float fbm(vec2 p) {
            return 0.55 * noise(p) + 0.3 * noise(p * 2.1 + 5.3) + 0.15 * noise(p * 4.3 + 9.1);
        }

        void fragment() {
            vec2 dir = normalize(wind);
            vec2 p = UV * size - wind * TIME;
            vec2 q = vec2(dot(p, dir) / 260.0, dot(p, vec2(-dir.y, dir.x)) / 70.0);
            float n = fbm(q + vec2(0.0, TIME * 0.08));
            float a = smoothstep(0.42, 0.8, n);
            COLOR = vec4(0.92, 0.95, 1.0, a * max_alpha * strength * (1.0 - sheltered(world)));
        }
        """;

    private static Shader? _hazeShader;
    private ColorRect? _haze;
    private Tween? _hazeTween;

    // Simulating a whole lifetime in one frame (GpuParticles2D.Preprocess) stalls weak GPUs, so the
    // fall is fast-forwarded over many frames. Hidden layers stop simulating, hence the faint alpha.
    private const float WarmupPerFrame = 0.5f;
    private const float WarmupAlpha = 0.02f;
    private const float WarmupFadeSeconds = 1f;
    private float _warmupLeft;

    private GpuParticles2D[] _layers = [];
    private Vector2 _viewSize;
    private bool _emitting;
    private Viewport? _viewport;

    public WeatherShelter? Shelter { get; init; }

    public SnowStyle Style { get; init; } = SnowStyle.Gentle;

    public bool Emitting
    {
        get => _emitting;
        set
        {
            _emitting = value;
            foreach (var layer in _layers)
                layer.Emitting = value;
            FadeHaze();
        }
    }

    public override void _Ready()
    {
        _viewport = GetViewport();
        _viewport.SizeChanged += OnViewportSizeChanged;
    }

    public override void _ExitTree()
    {
        if (_viewport != null)
            _viewport.SizeChanged -= OnViewportSizeChanged;
        _viewport = null;
    }

    public override void _Process(double delta)
    {
        if (!_emitting || _warmupLeft <= 0f) return;
        foreach (var layer in _layers)
            layer.RequestParticlesProcess(WarmupPerFrame);
        _warmupLeft -= WarmupPerFrame;
        if (_warmupLeft > 0f) return;
        foreach (var layer in _layers)
            layer.CreateTween().TweenProperty(layer, "modulate:a", 1f, WarmupFadeSeconds);
    }

    private void OnViewportSizeChanged() => Setup(_viewport!.GetVisibleRect().Size);

    public void Setup(Vector2 viewSize)
    {
        if (viewSize == _viewSize && _layers.Length > 0) return;
        _viewSize = viewSize;
        foreach (var old in _layers)
            old.QueueFree();
        _layers = new GpuParticles2D[Style.Layers.Length];
        for (int i = 0; i < Style.Layers.Length; i++)
        {
            _layers[i] = CreateLayer(Style, Style.Layers[i], viewSize);
            _layers[i].Emitting = _emitting;
            _layers[i].Modulate = new Color(1f, 1f, 1f, WarmupAlpha);
            AddChild(_layers[i]);
        }
        _warmupLeft = _layers.Max(l => (float)l.Lifetime);
        _haze?.QueueFree();
        _haze = Style.Swirl is { Haze: > 0f } swirl ? CreateHaze(swirl, viewSize) : null;
        if (_haze != null)
        {
            AddChild(_haze);
            ((ShaderMaterial)_haze.Material).SetShaderParameter("strength", _emitting ? 1f : 0f);
        }
        ApplyShelter();
    }

    public void ApplyShelter()
    {
        foreach (var layer in _layers) Shelter?.ApplyTo(layer.Material);
        Shelter?.ApplyTo(_haze?.Material);
    }

    private ColorRect CreateHaze(SnowStyle.Vortex swirl, Vector2 viewSize)
    {
        var material = new ShaderMaterial { Shader = _hazeShader ??= new Shader { Code = HazeShaderCode } };
        material.SetShaderParameter("size", viewSize);
        material.SetShaderParameter("wind", new Vector2(Style.WindX, 1f).Normalized() * Style.Layers[^1].Speed * 1.4f);
        material.SetShaderParameter("max_alpha", swirl.Haze);
        return new ColorRect
        {
            Name = "Haze",
            ZIndex = 101,
            Position = -viewSize / 2f,
            Size = viewSize,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = material,
        };
    }

    private void FadeHaze()
    {
        if (_haze == null || !IsInsideTree()) return;
        _hazeTween?.Kill();
        _hazeTween = CreateTween();
        _hazeTween.TweenProperty(_haze.Material, "shader_parameter/strength", _emitting ? 1f : 0f, 2.0f);
    }

    private static GpuParticles2D CreateLayer(SnowStyle style, SnowStyle.Layer layer, Vector2 viewSize)
    {
        var direction = new Vector2(style.WindX, 1f).Normalized();
        var lifetime = (viewSize.Y + 96) / (layer.Speed * 0.85f * direction.Y) * (style.Swirl?.LifetimeMargin ?? 1f);
        var drift = layer.Speed * direction.X * lifetime;
        var material = new ParticleProcessMaterial
        {
            Direction = new Vector3(direction.X, direction.Y, 0f),
            Spread = style.Spread,
            Gravity = Vector3.Zero,
            InitialVelocityMin = layer.Speed * 0.85f,
            InitialVelocityMax = layer.Speed * 1.15f,
            Color = new Color(1f, 1f, 1f, layer.Alpha),
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(viewSize.X * 0.6f + drift / 2f, 1f, 1f),
            DirectionalVelocityMin = layer.Sway * 0.6f,
            DirectionalVelocityMax = layer.Sway,
            DirectionalVelocityCurve = SwayCurve(lifetime, style.SwayPeriod),
            AnimOffsetMin = 0f,
            AnimOffsetMax = 1f,
        };
        return new GpuParticles2D
        {
            Name = "Snow" + layer.Name,
            ZIndex = 100,
            Emitting = false,
            Amount = Mathf.Max(1, Mathf.RoundToInt(layer.Amount * viewSize.X * viewSize.Y / BaseArea)),
            Lifetime = lifetime,
            LocalCoords = false,
            VisibilityRect = new Rect2(-viewSize.X - drift, -64, viewSize.X * 2 + drift * 2, viewSize.Y + 256),
            Texture = CreateFlakeStrip(layer.Flakes),
            Material = FlakeMaterial(layer.Flakes.Length),
            ProcessMaterial = style.Swirl is { } swirl ? SwirlMaterial(swirl, layer, direction, viewSize, drift) : material,
            Position = new Vector2(-drift / 2f, -viewSize.Y / 2f - 48),
        };
    }

    private static ShaderMaterial SwirlMaterial(SnowStyle.Vortex swirl, SnowStyle.Layer layer, Vector2 direction, Vector2 viewSize, float drift)
    {
        var material = new ShaderMaterial { Shader = _swirlShader ??= new Shader { Code = SwirlShaderCode } };
        var wind = direction * layer.Speed;
        material.SetShaderParameter("box_extents", new Vector2(viewSize.X * 0.6f + drift / 2f, 1f));
        material.SetShaderParameter("wind", wind);
        material.SetShaderParameter("alpha", layer.Alpha);
        material.SetShaderParameter("swirl_strength", swirl.Strength * layer.Speed);
        material.SetShaderParameter("swirl_scale", swirl.Scale);
        material.SetShaderParameter("swirl_drift", wind * swirl.Drift);
        material.SetShaderParameter("swirl_evolve", swirl.Evolve);
        material.SetShaderParameter("gust", swirl.Gust);
        return material;
    }

    private static ShaderMaterial FlakeMaterial(int frames)
    {
        var material = new ShaderMaterial { Shader = _flakeShader ??= new Shader { Code = FlakeShaderCode } };
        material.SetShaderParameter("frames", frames);
        return material;
    }

    private static CurveXyzTexture SwayCurve(float lifetime, float swayPeriod)
    {
        var x = new Curve { MinValue = -1f, MaxValue = 1f, BakeResolution = 256 };
        int cycles = Mathf.Max(1, Mathf.RoundToInt(lifetime / swayPeriod));
        int points = cycles * 8;
        for (int i = 0; i <= points; i++)
        {
            float t = i / (float)points;
            x.AddPoint(new Vector2(t, Mathf.Sin(t * cycles * Mathf.Tau)));
        }
        var zero = new Curve { MinValue = -1f, MaxValue = 1f };
        zero.AddPoint(new Vector2(0f, 0f));
        zero.AddPoint(new Vector2(1f, 0f));
        return new CurveXyzTexture { CurveX = x, CurveY = zero, CurveZ = zero };
    }

    private static Texture2D CreateFlakeStrip(string[] flakes)
    {
        const int cell = 8;
        var image = Image.CreateEmpty(cell * flakes.Length, cell, false, Image.Format.Rgba8);
        for (int f = 0; f < flakes.Length; f++)
        {
            var rows = flakes[f].Split('\n');
            int top = (cell - rows.Length) / 2;
            for (int y = 0; y < rows.Length; y++)
            {
                int left = (cell - rows[y].Length) / 2;
                for (int x = 0; x < rows[y].Length; x++)
                    if (rows[y][x] == '#')
                        image.SetPixel(f * cell + left + x, top + y, Colors.White);
            }
        }
        AddRim(image);
        return ImageTexture.CreateFromImage(image);
    }

    private static void AddRim(Image image)
    {
        int w = image.GetWidth(), h = image.GetHeight();
        bool Solid(int x, int y) => x >= 0 && y >= 0 && x < w && y < h && image.GetPixel(x, y) == Colors.White;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (!Solid(x, y) && (Solid(x - 1, y) || Solid(x, y - 1) || Solid(x - 1, y - 1)))
                    image.SetPixel(x, y, Rim);
    }
}
