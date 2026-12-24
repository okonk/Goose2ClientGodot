using Godot;

namespace Goose2Client.Map;

// Multiplies the world by (tint + lights). The 8-bit target clamps that sum to 1 before blending,
// so overlapping lights never push a pixel past its original colour. Matches NightLightMap in the editor.
public partial class LightMapOverlay : CanvasLayer
{
    public const int LightLayer = 1;

    // Godot applies at most 16 lights to one canvas item, so the screen is split into cells.
    private const int CellSize = 64;

    private readonly CanvasItemMaterial _material = new() { BlendMode = CanvasItemMaterial.BlendModeEnum.Mul };
    private readonly Node2D _cells = new() { Name = "Cells" };
    private Vector2I _grid;

    public LightMapOverlay()
    {
        Name = "LightMap";
        Layer = LightLayer;
    }

    public CanvasModulate Tint { get; } = new() { Name = "Tint", Color = Colors.White };

    public static void Target(PointLight2D light)
    {
        light.RangeLayerMin = LightLayer;
        light.RangeLayerMax = LightLayer;
    }

    public override void _Ready()
    {
        AddChild(Tint);
        AddChild(_cells);
        GetViewport().SizeChanged += Resize;
        Resize();
    }

    public override void _ExitTree() => GetViewport().SizeChanged -= Resize;

    private void Resize()
    {
        var grid = (Vector2I)(GetViewport().GetVisibleRect().Size / CellSize).Ceil();
        if (grid == _grid) return;
        _grid = grid;

        foreach (Node cell in _cells.GetChildren())
        {
            cell.QueueFree();
            _cells.RemoveChild(cell);
        }

        for (int y = 0; y < grid.Y; y++)
            for (int x = 0; x < grid.X; x++)
                _cells.AddChild(new ColorRect
                {
                    Position = new Vector2(x, y) * CellSize,
                    Size = new Vector2(CellSize, CellSize),
                    Color = Colors.White,
                    Material = _material,
                    MouseFilter = Control.MouseFilterEnum.Ignore,
                });
    }
}
