using System.Collections.Generic;
using Godot;

namespace Goose2Client.Map;

// Adds up the lights in an off-screen viewport, then multiplies the world by tint + lights. The viewport is HDR so
// that the shader sees how far overlapping lights overshoot and can scale them back without changing their colour.
// Matches NightLightMap in the editor. Godot's own 2D lights are not used because they stop at 16 per canvas item.
public partial class LightMapOverlay : Sprite2D
{
    // Draws after everything in the world canvas, including weather.
    private const int AboveWorld = 4000;
    private const float BlurMargin = 16f;

    private readonly SubViewport _lights = new()
    {
        Name = "LightViewport",
        UseHdr2D = true,
        TransparentBg = true,
        Disable3D = true,
        GuiDisableInput = true,
        RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
    };
    private readonly LightPainter _painter = new() { Name = "Lights" };
    private readonly ShaderMaterial _material = new() { Shader = GD.Load<Shader>("res://Assets/Shaders/light_map.gdshader") };

    public LightMapOverlay()
    {
        Name = "LightMap";
        ZIndex = AboveWorld;
        ZAsRelative = false;
        Centered = false;
        ProcessPriority = LightShadows.AfterCamera + 1;
        Material = _material;
        _lights.AddChild(_painter);
        AddChild(_lights);
        AddChild(Tint);
    }

    public ColorRect Tint { get; } = new() { Name = "Tint", Color = Colors.White, Visible = false };

    public IReadOnlyList<WallEdge> Walls
    {
        set => _painter.SetWalls(value);
    }

    public override void _Process(double delta)
    {
        Visible = Tint.Color != Colors.White;
        _lights.RenderTargetUpdateMode = Visible ? SubViewport.UpdateMode.Always : SubViewport.UpdateMode.Disabled;
        if (!Visible) return;

        var view = GetViewport();
        var size = (Vector2I)view.GetVisibleRect().Size;
        if (_lights.Size != size) _lights.Size = size;
        Texture ??= _lights.GetTexture();
        var canvas = view.GetCanvasTransform();
        _lights.CanvasTransform = canvas;
        GlobalTransform = canvas.AffineInverse();
        _material.SetShaderParameter("tint", new Vector3(Tint.Color.R, Tint.Color.G, Tint.Color.B));
        _painter.Paint(view, (canvas.AffineInverse() * view.GetVisibleRect()).Grow(BlurMargin));
    }

    private partial class LightPainter : Node2D
    {
        private const float FlameSize = 28f;
        private const int SoftSteps = 12;

        private sealed class Shape
        {
            public Vector2 Position;
            public int Radius;
            public bool Shadows;
            public int Walls;
            public float Rotation;
            public Vector2[] Points = System.Array.Empty<Vector2>();
            public Vector2[] Uvs = System.Array.Empty<Vector2>();
            public int[] Indices = System.Array.Empty<int>();
            public float Share = 1f;
            public ulong Seen;
        }

        private readonly Dictionary<ulong, Shape> _shapes = new();
        private readonly List<(Shape Shape, Color Color)> _lit = new();
        private readonly List<ulong> _gone = new();
        private readonly Texture2D _glow = GD.Load<Texture2D>("res://Assets/Textures/light_gradient.png");
        private IReadOnlyList<WallEdge> _walls = System.Array.Empty<WallEdge>();
        private int _wallVersion;
        private ulong _frame;

        public LightPainter()
        {
            Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/light_sum.gdshader") };
        }

        public void SetWalls(IReadOnlyList<WallEdge> walls)
        {
            _walls = walls;
            _wallVersion++;
        }

        public void Paint(Viewport world, Rect2 screen)
        {
            _frame++;
            _lit.Clear();
            foreach (Node node in GetTree().GetNodesInGroup(WorldLight.LightGroup))
            {
                if (node is not WorldLight { Enabled: true, Energy: > 0f, Radius: > 0 } light || light.GetViewport() != world) continue;
                var position = light.GlobalPosition;
                if (!screen.Grow(light.Reach).HasPoint(position) || !light.IsVisibleInTree()) continue;
                _lit.Add((ShapeFor(light, position), light.Color with { A = light.Energy }));
            }

            if (_frame % 120 == 0) Forget();
            QueueRedraw();
        }

        private Shape ShapeFor(WorldLight light, Vector2 position)
        {
            if (!_shapes.TryGetValue(light.GetInstanceId(), out var shape))
                _shapes[light.GetInstanceId()] = shape = new Shape { Walls = -1 };
            shape.Seen = _frame;
            if (shape.Walls == _wallVersion && shape.Position == position && shape.Radius == light.Radius
                && shape.Rotation == light.Rotation && shape.Shadows == light.CastsShadows)
                return shape;

            (shape.Position, shape.Radius, shape.Rotation) = (position, light.Radius, light.Rotation);
            (shape.Shadows, shape.Walls) = (light.CastsShadows, _wallVersion);
            var near = light.CastsShadows
                ? LightReach.Near(position.X, position.Y, light.Reach + 2f * FlameSize, _walls)
                : new List<WallEdge>();
            bool soft = near.Count > 0;
            var origins = soft
                ? LightReach.Spread(position.X, position.Y, FlameSize, SoftSteps, near)
                : new List<(float X, float Y)> { (position.X, position.Y) };

            var points = new List<Vector2>();
            var uvs = new List<Vector2>();
            var indices = new List<int>();
            void Add(Vector2 point)
            {
                points.Add(point);
                uvs.Add(new Vector2(0.5f, 0.5f) + (point - position).Rotated(-light.Rotation) / (2f * light.Reach));
            }

            foreach (var (x, y) in origins)
            {
                var outline = LightReach.Outline(x, y, light.Reach + (soft ? FlameSize : 0f), near);
                int first = points.Count;
                Add(new Vector2(x, y));
                for (int i = 0; i < outline.Count; i++)
                {
                    Add(new Vector2(x + outline[i].X, y + outline[i].Y));
                    indices.Add(first);
                    indices.Add(first + 1 + i);
                    indices.Add(first + 1 + (i + 1) % outline.Count);
                }
            }
            (shape.Points, shape.Uvs, shape.Indices, shape.Share) = (points.ToArray(), uvs.ToArray(), indices.ToArray(), 1f / origins.Count);
            return shape;
        }

        private void Forget()
        {
            _gone.Clear();
            foreach (var (id, shape) in _shapes)
                if (shape.Seen != _frame && !IsInstanceIdValid(id)) _gone.Add(id);
            foreach (ulong id in _gone) _shapes.Remove(id);
        }

        public override void _Draw()
        {
            int points = 0, corners = 0;
            foreach (var (shape, _) in _lit)
            {
                points += shape.Points.Length;
                corners += shape.Indices.Length;
            }
            if (points == 0) return;

            var positions = new Vector2[points];
            var uvs = new Vector2[points];
            var colors = new Color[points];
            var indices = new int[corners];
            int first = 0, index = 0;
            foreach (var (shape, color) in _lit)
            {
                shape.Points.CopyTo(positions, first);
                shape.Uvs.CopyTo(uvs, first);
                System.Array.Fill(colors, color with { A = color.A * shape.Share }, first, shape.Points.Length);
                foreach (int corner in shape.Indices) indices[index++] = first + corner;
                first += shape.Points.Length;
            }
            RenderingServer.CanvasItemAddTriangleArray(GetCanvasItem(), indices, positions, colors, uvs, texture: _glow.GetRid());
        }
    }
}
