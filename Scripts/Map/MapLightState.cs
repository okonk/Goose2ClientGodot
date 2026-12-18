using System.Collections.Generic;
using MapEditor.Core;

namespace Goose2Client.Map;

public sealed class MapLightState
{
    private readonly IReadOnlyList<MapLight> _lights;
    private readonly Dictionary<string, bool> _groups = new();

    public MapLightState(IReadOnlyList<MapLight> lights)
    {
        _lights = lights;
    }

    public int Count => _lights.Count;

    public MapLight this[int index] => _lights[index];

    public void SetGroup(string group, bool on) => _groups[group] = on;

    public bool IsOn(int index)
    {
        MapLight light = _lights[index];
        if (light.Group is { } group && _groups.TryGetValue(group, out bool on))
        {
            return on;
        }

        return (light.Flags & MapLightFlags.StartsOff) == 0;
    }

    public float Energy(int index, float darkness, double timeSeconds)
        => IsOn(index) ? (float)MapLightMath.Energy(_lights[index], darkness, timeSeconds, index) : 0f;
}
