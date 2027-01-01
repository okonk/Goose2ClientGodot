using System.Collections.Generic;
using Godot;
using MapEditor.Core;

namespace Goose2Client.Map;

public partial class MapLightLayer : Node2D
{
    private readonly AmbienceManager _ambience;
    private readonly List<WorldLight> _nodes = new();
    private MapLightState _state = new(System.Array.Empty<MapLight>());
    private double _time;

    public MapLightLayer(AmbienceManager ambience)
    {
        _ambience = ambience;
    }

    public MapLightState State => _state;

    public IReadOnlyList<WorldLight> Lights => _nodes;

    public void Setup(MapDocument map)
    {
        foreach (WorldLight node in _nodes)
        {
            node.QueueFree();
        }

        _nodes.Clear();
        _state = new MapLightState(map.Lights.ToArray());
        for (int i = 0; i < _state.Count; i++)
        {
            MapLight light = _state[i];
            var node = new WorldLight
            {
                Name = $"Light{i}",
                Radius = light.Radius,
                Rotation = (float)MapLightMath.Rotation(MapLightMath.Seed(light)),
                Color = new Color(light.Color | 0xFFu),
                Position = new Vector2(light.X, light.Y),
                Energy = 0,
                CastsShadows = (light.Flags & MapLightFlags.NoShadows) == 0,
            };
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
            _nodes[i].SteadyEnergy = energy / (float)MapLightMath.FlickerFactor(_state[i], _time, i);
            _nodes[i].Enabled = energy > 0f;
        }
    }
}
