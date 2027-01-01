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
    private const int Downscale = 2;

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

    private Color _tint = Colors.White;

    public LightMapOverlay()
    {
        Name = "LightMap";
        ZIndex = AboveWorld;
        ZAsRelative = false;
        Centered = false;
        TextureFilter = TextureFilterEnum.Linear;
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
        var size = (Vector2I)(view.GetVisibleRect().Size / Downscale).Ceil();
        if (_lights.Size != size) _lights.Size = size;
        Texture ??= _lights.GetTexture();
        var canvas = view.GetCanvasTransform();
        _lights.CanvasTransform = canvas.Scaled(Vector2.One / Downscale);
        GlobalTransform = canvas.AffineInverse() * Transform2D.Identity.Scaled(Vector2.One * Downscale);
        if (_tint != Tint.Color)
        {
            _tint = Tint.Color;
            _material.SetShaderParameter("tint", new Vector3(_tint.R, _tint.G, _tint.B));
        }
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
            public bool StopsAtWalls;
            public bool Walled;
            public int Walls;
            public float Rotation;
            public Color Color;
            public ulong Seen;
            public bool Shown = true;
            public Rid Item;
        }

        private readonly Dictionary<ulong, Shape> _shapes = new();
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
            foreach (Node node in GetTree().GetNodesInGroup(WorldLight.LightGroup))
            {
                if (node is not WorldLight { Enabled: true, Energy: > 0f, Radius: > 0 } light || light.GetViewport() != world) continue;
                var position = light.GlobalPosition;
                if (!screen.Grow(light.Reach).HasPoint(position) || !light.IsVisibleInTree()) continue;
                RenderingServer.CanvasItemSetModulate(ShapeFor(light, position).Item, new Color(1f, 1f, 1f, light.Energy));
            }

            _gone.Clear();
            foreach (var (id, shape) in _shapes)
            {
                bool lit = shape.Seen == _frame;
                if (shape.Shown != lit) RenderingServer.CanvasItemSetVisible(shape.Item, shape.Shown = lit);
                if (!lit && !IsInstanceIdValid(id)) _gone.Add(id);
            }
            foreach (ulong id in _gone)
            {
                RenderingServer.FreeRid(_shapes[id].Item);
                _shapes.Remove(id);
            }
        }

        public override void _Notification(int what)
        {
            if (what != NotificationPredelete) return;
            foreach (var shape in _shapes.Values) RenderingServer.FreeRid(shape.Item);
            _shapes.Clear();
        }

        private List<WallEdge> WallsNear(WorldLight light, Vector2 position) =>
            LightReach.Near(position.X, position.Y, light.Reach + 2f * FlameSize, _walls);

        private Shape ShapeFor(WorldLight light, Vector2 position)
        {
            if (!_shapes.TryGetValue(light.GetInstanceId(), out var shape))
            {
                _shapes[light.GetInstanceId()] = shape = new Shape { Walls = -1, Item = RenderingServer.CanvasItemCreate() };
                RenderingServer.CanvasItemSetParent(shape.Item, GetCanvasItem());
                RenderingServer.CanvasItemSetMaterial(shape.Item, Material.GetRid());
            }
            shape.Seen = _frame;
            bool moved = shape.Position != position;
            if (moved) RenderingServer.CanvasItemSetTransform(shape.Item, new Transform2D(0f, position));
            shape.Position = position;
            if (shape.Walls == _wallVersion && !(moved && shape.Walled) && !(moved && light.StopsAtWalls && WallsNear(light, position).Count > 0) && shape.Radius == light.Radius
                && shape.Rotation == light.Rotation && shape.Color == light.Color && shape.StopsAtWalls == light.StopsAtWalls)
                return shape;

            (shape.Radius, shape.Rotation) = (light.Radius, light.Rotation);
            (shape.StopsAtWalls, shape.Walls, shape.Color) = (light.StopsAtWalls, _wallVersion, light.Color);
            var near = light.StopsAtWalls ? WallsNear(light, position) : new List<WallEdge>();
            bool soft = shape.Walled = near.Count > 0;
            var origins = soft
                ? LightReach.Spread(position.X, position.Y, FlameSize, SoftSteps, near)
                : new List<(float X, float Y)> { (position.X, position.Y) };

            var points = new List<Vector2>();
            var uvs = new List<Vector2>();
            var indices = new List<int>();
            void Add(Vector2 point)
            {
                points.Add(point - position);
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
            var colors = new Color[points.Count];
            System.Array.Fill(colors, light.Color with { A = 1f / origins.Count });
            RenderingServer.CanvasItemClear(shape.Item);
            RenderingServer.CanvasItemAddTriangleArray(shape.Item, indices.ToArray(), points.ToArray(), colors, uvs.ToArray(), texture: _glow.GetRid());
            return shape;
        }
    }
}
