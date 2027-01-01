using Godot;
using MapEditor.Core;

namespace Goose2Client.Map;

public partial class WorldLight : Node2D
{
    public const string LightGroup = "world_lights";

    [Export]
    public int Radius { get; set; }

    public float Energy { get; set; }

    public float SteadyEnergy { get; set; }

    public Color Color { get; set; } = Colors.White;

    public bool Enabled { get; set; } = true;

    public bool CastsShadows { get; set; } = true;

    public bool StopsAtWalls { get; set; } = true;

    public float Reach => Radius * (float)MapLightMath.Reach;

    public override void _EnterTree() => AddToGroup(LightGroup);
}
