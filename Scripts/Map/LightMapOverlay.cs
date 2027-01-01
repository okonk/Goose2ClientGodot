using System.Collections.Generic;
using Godot;

namespace Goose2Client.Map;

// Paints (tint + lights) into an off-screen group, then multiplies the world by it. The 8-bit group clamps
// that sum to 1, so overlapping lights never push a pixel past its original colour. Matches NightLightMap in
// the editor. Godot's own 2D lights are not used because they stop at 16 per canvas item.
public partial class LightMapOverlay : CanvasGroup
{
    // Draws after everything in the world canvas, including weather.
    private const int AboveWorld = 4000;
    private const float BlurMargin = 16f;

    private readonly LightPainter _painter = new() { Name = "Lights" };

    public LightMapOverlay()
    {
        Name = "LightMap";
        ZIndex = AboveWorld;
        ZAsRelative = false;
        ProcessPriority = LightShadows.AfterCamera + 1;
        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/light_map.gdshader") };
        AddChild(Tint);
        AddChild(_painter);
    }

    public ColorRect Tint { get; } = new() { Name = "Tint", Color = Colors.White, MouseFilter = Control.MouseFilterEnum.Ignore };

    public IReadOnlyList<WallEdge> Walls
    {
        set => _painter.SetWalls(value);
    }

    public override void _Process(double delta)
    {
        var screen = GetViewport().GetCanvasTransform().AffineInverse() * GetViewport().GetVisibleRect();
        var covered = screen.Grow(BlurMargin);
        Visible = Tint.Color != Colors.White;
        if (!Visible) return;
        Tint.Position = covered.Position;
        Tint.Size = covered.Size;
        _painter.Paint(covered);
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
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        }

        public void SetWalls(IReadOnlyList<WallEdge> walls)
        {
            _walls = walls;
            _wallVersion++;
        }

        public void Paint(Rect2 screen)
        {
            _frame++;
            _lit.Clear();
            foreach (Node node in GetTree().GetNodesInGroup(WorldLight.LightGroup))
            {
                if (node is not WorldLight { Enabled: true, Energy: > 0f, Radius: > 0 } light || light.GetViewport() != GetViewport()) continue;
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
