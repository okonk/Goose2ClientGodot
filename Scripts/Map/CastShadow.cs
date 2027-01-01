using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Goose2Client.Map;

public partial class CastShadow : CanvasGroup
{
    private const float GroundSquash = 0.75f;
    private const float BlurMargin = 8f;
    private const float LowAlpha = 0.85f;
    private const float SlideStep = 2f;
    private const float SlideShade = 0.3f;
    private const float AlphaStep = 0.002f;
    private static readonly StringName AlphaName = "alpha", FadesName = "fades", TipName = "tip";
    private static Shader? _shader;

    private readonly Silhouettes _silhouettes = new();
    private Silhouettes? _still;
    private Cutout? _cutout;
    private readonly List<ShadowShape> _drawn = new();
    private readonly ShaderMaterial _material = new();
    private (ShadowShape Shape, Vector2 Away, float Stretch)? _cast;
    private float _alpha = -1f;

    public CastShadow()
    {
        ZIndex = 13;
        ZAsRelative = false;
        FitMargin = BlurMargin;
        ClearMargin = BlurMargin;
        _material.Shader = _shader ??= GD.Load<Shader>("res://Assets/Shaders/cast_shadow.gdshader");
        Material = _material;
        AddChild(_silhouettes);
    }

    public void FromLight(ShadowShape shape, Vector2 away, float stretch, float alpha)
    {
        Visible = true;
        SetAlpha(shape.Low ? alpha * LowAlpha : alpha);
        if (_cast == (shape, away, stretch)) return;
        _cast = (shape, away, stretch);

        Position = shape.Feet;
        _silhouettes.Shapes = new[] { shape };
        _silhouettes.Origin = shape.Feet;
        Aim(away, stretch);
        _silhouettes.QueueRedraw();
        _material.SetShaderParameter(FadesName, !shape.Low);
        _material.SetShaderParameter(TipName, away * stretch * shape.Height * new Vector2(1f, GroundSquash));
    }

    // The still shapes never move, so they are only drawn again when their list or the sun changes.
    public void FromSun(IReadOnlyList<ShadowShape> moving, IReadOnlyList<ShadowShape> still, IReadOnlyList<Rect2> roofs, Vector2 away, float stretch, float alpha)
    {
        var lean = _silhouettes.Lean;
        Visible = true;
        SetAlpha(alpha);
        Aim(away, stretch);
        if (lean != _silhouettes.Lean || !_drawn.SequenceEqual(moving))
        {
            _drawn.Clear();
            _drawn.AddRange(moving);
            _silhouettes.Shapes = _drawn;
            _silhouettes.QueueRedraw();
        }
        if (_still == null)
        {
            AddChild(_still = new Silhouettes());
            _material.SetShaderParameter(FadesName, false);
        }
        if (_cutout == null) AddChild(_cutout = new Cutout());
        if (!ReferenceEquals(_cutout.Areas, roofs))
        {
            _cutout.Areas = roofs;
            _cutout.QueueRedraw();
        }
        if (!ReferenceEquals(_still.Shapes, still) || _still.Lean != _silhouettes.Lean)
        {
            (_still.Shapes, _still.Lean, _still.BroadSide, _still.Slide) = (still, _silhouettes.Lean, _silhouettes.BroadSide, _silhouettes.Slide);
            _still.QueueRedraw();
        }
    }

    private void SetAlpha(float alpha)
    {
        if (Mathf.Abs(alpha - _alpha) < AlphaStep) return;
        _alpha = alpha;
        _material.SetShaderParameter(AlphaName, alpha);
    }

    private void Aim(Vector2 away, float stretch)
    {
        var squash = new Vector2(1f, GroundSquash);
        _silhouettes.Lean = new Transform2D(ShadowMath.Side(away, broad: false) * squash, -away * stretch * squash, Vector2.Zero);
        _silhouettes.BroadSide = ShadowMath.Side(away, broad: true) * squash;
        _silhouettes.Slide = away * stretch * squash;
    }

    // Drawn last in the group to subtract whatever shadow landed indoors. A blend_disabled shader would be
    // simpler, but the OpenGL renderer then blanks the whole world.
    private partial class Cutout : Node2D
    {
        public Cutout() => Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Sub };

        public IReadOnlyList<Rect2> Areas { get; set; } = System.Array.Empty<Rect2>();

        public override void _Draw()
        {
            foreach (var area in Areas) DrawRect(area, Colors.White);
        }
    }

    private partial class Silhouettes : Node2D
    {
        public IReadOnlyList<ShadowShape> Shapes { get; set; } = System.Array.Empty<ShadowShape>();

        public Vector2 Origin { get; set; }

        public Transform2D Lean { get; set; }

        // Turning a wide body fully towards the light swings its corners out in front of it.
        public Vector2 BroadSide { get; set; }

        public Vector2 Slide { get; set; }

        public override void _Draw()
        {
            foreach (var shape in Shapes)
            {
                if (shape.Low)
                {
                    DrawSlide(shape);
                    continue;
                }
                if (shape.Box is { } size)
                {
                    DrawSetTransform(shape.Feet - Origin);
                    DrawColoredPolygon(ShadowMath.BoxShadow(size, Slide * shape.Height), Colors.Black);
                    continue;
                }
                DrawSetTransformMatrix(new Transform2D(shape.Broad ? BroadSide : Lean.X, Lean.Y, shape.Feet - Origin));
                foreach (var (texture, offset) in shape.Frames)
                    DrawTexture(texture, offset - texture.GetSize() / 2f, Colors.Black);
            }
        }

        // Faint copies pile up near the prop and thin out towards the end, which softens the far edge.
        private void DrawSlide(ShadowShape shape)
        {
            var slide = Slide * shape.Height;
            int steps = Mathf.Max(1, Mathf.CeilToInt(slide.Length() / SlideStep));
            for (int i = 1; i <= steps; i++)
            {
                DrawSetTransform(shape.Feet - Origin + slide * i / steps);
                foreach (var (texture, offset) in shape.Frames)
                    DrawTexture(texture, offset - texture.GetSize() / 2f, new Color(0f, 0f, 0f, SlideShade));
            }
        }
    }
}
