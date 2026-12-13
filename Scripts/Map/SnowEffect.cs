using Godot;

namespace Goose2Client.Map;

public partial class SnowEffect : Node2D
{
    private readonly record struct Layer(string Name, int Amount, float Speed, float Alpha, bool ScreenSpace, float Sway, string[] Flakes);

    private static readonly Layer[] Layers =
    [
        new("Far", 260, 20f, 0.7f, true, 5f, [Dot]),
        new("Mid", 200, 34f, 0.9f, false, 9f, [Dot, Plus, Blob]),
        new("Near", 60, 55f, 1f, false, 14f, [Blob, Star, BigStar, BigBlob]),
    ];

    private const string Dot = "##\n##";
    private const string Plus = ".#.\n###\n.#.";
    private const string Blob = ".##.\n####\n####\n.##.";
    private const string Star = "#.#\n.#.\n#.#";
    private const string BigStar = "..#..\n#.#.#\n.###.\n#.#.#\n..#..";
    private const string BigBlob = ".###.\n#####\n#####\n#####\n.###.";
    private static readonly Color Rim = new(0.7f, 0.72f, 0.98f, 0.85f);
    private const float WindX = 0.22f;
    private const float SwayPeriod = 3.5f;

    private const float BaseArea = 640f * 360f;

    // Nearest-filtered flakes at fractional positions drop or double pixel columns as they move,
    // so each flake's centre is snapped to a whole canvas pixel before drawing.
    private const string FlakeShaderCode = """
        shader_type canvas_item;
        render_mode skip_vertex_transform;
        uniform int frames = 1;
        varying vec4 tint;

        void vertex() {
            VERTEX.x /= float(frames);
            vec2 origin = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xy;
            vec2 onCanvas = (CANVAS_MATRIX * vec4(origin, 0.0, 1.0)).xy;
            VERTEX = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy + (round(onCanvas) - onCanvas);
            int frame = clamp(int(float(frames) * INSTANCE_CUSTOM.z), 0, frames - 1);
            UV.x = (UV.x + float(frame)) / float(frames);
            tint = COLOR;
        }

        void fragment() {
            ivec2 size = textureSize(TEXTURE, 0);
            ivec2 texel = clamp(ivec2(floor(UV * vec2(size))), ivec2(0), size - ivec2(1));
            COLOR = texelFetch(TEXTURE, texel, 0) * tint;
        }
        """;

    private static Shader? _flakeShader;

    private GpuParticles2D[] _layers = [];
    private Vector2 _viewSize;
    private bool _emitting;
    private Viewport? _viewport;

    public bool Emitting
    {
        get => _emitting;
        set
        {
            _emitting = value;
            foreach (var layer in _layers)
                layer.Emitting = value;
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

    private void OnViewportSizeChanged() => Setup(_viewport!.GetVisibleRect().Size);

    public void Setup(Vector2 viewSize)
    {
        if (viewSize == _viewSize && _layers.Length > 0) return;
        _viewSize = viewSize;
        foreach (var old in _layers)
            old.QueueFree();
        _layers = new GpuParticles2D[Layers.Length];
        for (int i = 0; i < Layers.Length; i++)
        {
            _layers[i] = CreateLayer(Layers[i], viewSize);
            _layers[i].Emitting = _emitting;
            AddChild(_layers[i]);
        }
    }

    private static GpuParticles2D CreateLayer(Layer layer, Vector2 viewSize)
    {
        var lifetime = (viewSize.Y + 96) / (layer.Speed * 0.85f);
        var drift = WindX * layer.Speed * lifetime;
        var material = new ParticleProcessMaterial
        {
            Direction = new Vector3(WindX, 1f, 0f),
            Spread = 12f,
            Gravity = Vector3.Zero,
            InitialVelocityMin = layer.Speed * 0.85f,
            InitialVelocityMax = layer.Speed * 1.15f,
            Color = new Color(1f, 1f, 1f, layer.Alpha),
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(viewSize.X * 0.6f + drift / 2f, 1f, 1f),
            DirectionalVelocityMin = layer.Sway * 0.6f,
            DirectionalVelocityMax = layer.Sway,
            DirectionalVelocityCurve = SwayCurve(lifetime),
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
            Preprocess = lifetime,
            LocalCoords = layer.ScreenSpace,
            VisibilityRect = new Rect2(-viewSize.X - drift, -64, viewSize.X * 2 + drift * 2, viewSize.Y + 256),
            Texture = CreateFlakeStrip(layer.Flakes),
            Material = FlakeMaterial(layer.Flakes.Length),
            ProcessMaterial = material,
            Position = new Vector2(-drift / 2f, -viewSize.Y / 2f - 48),
        };
    }

    private static ShaderMaterial FlakeMaterial(int frames)
    {
        var material = new ShaderMaterial { Shader = _flakeShader ??= new Shader { Code = FlakeShaderCode } };
        material.SetShaderParameter("frames", frames);
        return material;
    }

    private static CurveXyzTexture SwayCurve(float lifetime)
    {
        var x = new Curve { MinValue = -1f, MaxValue = 1f, BakeResolution = 256 };
        int cycles = Mathf.Max(1, Mathf.RoundToInt(lifetime / SwayPeriod));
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
