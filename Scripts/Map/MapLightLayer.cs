using System.Collections.Generic;
using Godot;
using MapEditor.Core;

namespace Goose2Client.Map;

public partial class MapLightLayer : Node2D
{
    private const float TextureRadius = 128f;

    private readonly AmbienceManager _ambience;
    private readonly List<PointLight2D> _nodes = new();
    private MapLightState _state = new(System.Array.Empty<MapLight>());
    private double _time;

    public MapLightLayer(AmbienceManager ambience)
    {
        _ambience = ambience;
    }

    public MapLightState State => _state;

    public IReadOnlyList<PointLight2D> Lights => _nodes;

    public void Setup(MapDocument map)
    {
        foreach (PointLight2D node in _nodes)
        {
            node.QueueFree();
        }

        _nodes.Clear();
        _state = new MapLightState(map.Lights.ToArray());
        var texture = GD.Load<Texture2D>("res://Assets/Textures/light_gradient.png");
        for (int i = 0; i < _state.Count; i++)
        {
            MapLight light = _state[i];
            var node = new PointLight2D
            {
                Name = $"Light{i}",
                Texture = texture,
                BlendMode = Light2D.BlendModeEnum.Add,
                TextureScale = light.Radius * (float)MapLightMath.Reach / TextureRadius,
                Rotation = (float)MapLightMath.Rotation(MapLightMath.Seed(light)),
                Color = new Color(light.Color | 0xFFu),
                Position = new Vector2(light.X, light.Y),
                Energy = 0,
            };
            LightMapOverlay.Target(node);
            AddChild(node);
            _nodes.Add(node);
        }

        UpdateEnergy();
    }

    public void SetGroup(string group, bool on)
    {
        _state.SetGroup(group, on);
        UpdateEnergy();
    }

    public override void _Process(double delta)
    {
        _time += delta;
        UpdateEnergy();
    }

    private void UpdateEnergy()
    {
        float darkness = _ambience.Darkness;
        for (int i = 0; i < _nodes.Count; i++)
        {
            float energy = _state.Energy(i, darkness, _time);
            _nodes[i].Energy = energy;
            _nodes[i].Enabled = energy > 0f;
        }
    }
}
