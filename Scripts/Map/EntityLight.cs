using Godot;

namespace Goose2Client.Map;

public partial class EntityLight : PointLight2D
{
    public const string NodeName = "EntityLight";
    private const float TextureRadius = 128f;

    private readonly AmbienceManager _ambience;
    private readonly int _seed;
    private double _time;

    public EntityLight(AmbienceManager ambience, int radius, float intensity, uint color, float flicker, int seed)
    {
        _ambience = ambience;
        _seed = seed;
        Flicker = flicker;
        Name = NodeName;
        Texture = GD.Load<Texture2D>("res://Assets/Textures/light_gradient.png");
        BlendMode = BlendModeEnum.Add;
        TextureScale = radius * (float)MapEditor.Core.MapLightMath.Reach / TextureRadius;
        Rotation = (float)MapEditor.Core.MapLightMath.Rotation(seed);
        Color = new Color(color | 0xFFu);
        Position = new Vector2(0, -24);
        Intensity = intensity;
        Energy = 0;
        LightMapOverlay.Target(this);
    }

    public float Intensity { get; }

    public float Flicker { get; }

    public override void _Process(double delta)
    {
        _time += delta;
        Energy = Intensity * _ambience.Darkness * (float)MapEditor.Core.MapLightMath.FlickerFactor(Flicker, _time, _seed);
    }

    public static void Apply(Node2D character, AmbienceManager ambience, int radius, float intensity, uint color, float flicker, int seed)
    {
        if (character.GetNodeOrNull<EntityLight>(NodeName) is { } old)
        {
            character.RemoveChild(old);
            old.QueueFree();
        }

        if (radius > 0 && intensity > 0)
        {
            character.AddChild(new EntityLight(ambience, radius, intensity, color, flicker, seed));
        }
    }
}
