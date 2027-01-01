using System;
using System.Collections.Generic;
using Godot;
using MapEditor.Core;

namespace Goose2Client.Map;

public partial class LightShadows : Node2D
{
    private const float VisibleAlpha = 0.02f;
    private const int MaxShadows = 48;
    public const int AfterCamera = 60;
    private const float ScreenMargin = 96f;
    private const float TallestProp = 160f;

    private readonly record struct Source(WorldLight Light, Vector2 Position, float Radius, float Energy, float? WallFoot);

    private readonly List<CastShadow> _pool = new();
    private readonly CastShadow _sun = new() { Name = "SunShadow" };
    private const float SunArea = 320f;
    private const float SunSteps = 2000f;

    private readonly List<ShadowShape> _shapes = new();
    private List<ShadowShape> _sunProps = new();
    private List<Rect2> _roofs = new();
    private Rect2 _sunArea;
    private List<ShadowShape> _props = new();
    private bool _propsStale = true;
    private bool _wallsShown;
    private static readonly List<ShadowShape> NoProps = new();
    private readonly List<Source> _sources = new();
    private readonly List<(int Source, float Strength)> _near = new();
    private MapDocument _map = null!;
    private AmbienceManager _ambience = null!;
    private Node _characters = null!;
    private SpriteCache _cache = null!;

    // Maps leave the ground layer empty behind walls; props and wall fronts stand on a floor tile.
    public static bool IsSolid(MapTile tile) => tile.IsBlocked && tile.GetLayer(0).Graphic == 0;

    public void Setup(MapDocument map, AmbienceManager ambience, Node characters, SpriteCache cache)
    {
        _map = map;
        _ambience = ambience;
        _characters = characters;
        _cache = cache;
        ProcessPriority = AfterCamera;
        AddChild(_sun);
        RebuildWalls();
    }

    public void PropsChanged() => _propsStale = true;

    public void RebuildWalls()
    {
        _wallsShown = GameManager.Instance.MapShadows;
        _ambience.LightMap.Walls = _wallsShown
            ? LightReach.Edges(ShadowOutline.Trace(_map.Width, _map.Height, SolidAt), MapDocument.TilePixels)
            : Array.Empty<WallEdge>();
    }

    public override void _Process(double delta)
    {
        bool characters = GameManager.Instance.CharacterShadows, props = GameManager.Instance.MapShadows;
        if (_wallsShown != props) RebuildWalls();
        if (_propsStale)
        {
            _propsStale = false;
            _props = ShadowShape.Props(_map, _cache);
            _sunArea = default;
        }

        int used = 0;
        var screen = GetViewport().GetCanvasTransform().AffineInverse() * GetViewport().GetVisibleRect();
        var near = screen.Grow(ScreenMargin);
        CollectSources(screen);
        _shapes.Clear();
        var sun = Sun();
        if (characters && (_sources.Count > 0 || sun.Alpha >= VisibleAlpha))
        {
            foreach (Node node in _characters.GetChildren())
                if (node is Character.Character { Visible: true } character && near.HasPoint(character.Position))
                {
                    var shape = ShadowShape.Of(character);
                    if (!Indoors(character.Position)) _shapes.Add(shape);
                    used = CastFrom(shape, character, used);
                }
        }

        if (props && _sources.Count > 0)
        {
            var reach = screen.Grow(TallestProp * 1.5f);
            foreach (var prop in _props)
                if (reach.HasPoint(prop.Feet))
                    used = CastFrom(prop, null, used);
        }

        for (int i = used; i < _pool.Count; i++)
            _pool[i].Visible = false;
        CastFromSun(characters || props ? sun : default, screen, props);
    }

    private (float X, float Y, float Stretch, float Alpha) Sun() => _ambience.HasDayCycle
        ? ShadowMath.Sun(Mathf.Round(_ambience.TimeOfDay * SunSteps) / SunSteps, _ambience.CurrentWeather != WeatherType.Clear)
        : default;

    private void CastFromSun((float X, float Y, float Stretch, float Alpha) sun, Rect2 screen, bool props)
    {
        _sun.Visible = sun.Alpha >= VisibleAlpha;
        if (!_sun.Visible) return;
        var needed = screen.Grow(TallestProp * 1.5f);
        if (!_sunArea.Encloses(needed))
        {
            _sunArea = needed.Grow(SunArea);
            _sunProps = _props.FindAll(p => _sunArea.HasPoint(p.Feet) && !Indoors(p.Feet));
            _roofs = ShadowShape.Roofs(_map, _sunArea);
        }
        _sun.FromSun(_shapes, props ? _sunProps : NoProps, _roofs, new Vector2(sun.X, sun.Y), sun.Stretch, sun.Alpha);
    }

    private void CollectSources(Rect2 screen)
    {
        _sources.Clear();
        var world = GetViewport();
        foreach (Node node in GetTree().GetNodesInGroup(WorldLight.LightGroup))
        {
            if (node is not WorldLight { Enabled: true, Energy: > 0f } light || light.GetViewport() != world) continue;
            float reach = light.Reach;
            var position = light.GlobalPosition;
            if (screen.Grow(reach + ScreenMargin).HasPoint(position))
            {
                int x = Mathf.FloorToInt(position.X / MapDocument.TilePixels), y = Mathf.FloorToInt(position.Y / MapDocument.TilePixels);
                float? foot = light.GetParent() is MapLightLayer ? ShadowShape.WallFoot(_map, x, y) : null;
                _sources.Add(new Source(light, position, light.Radius, light.SteadyEnergy, foot));
            }
        }
    }

    private int CastFrom(ShadowShape shape, Character.Character? owner, int used)
    {
        if (_sources.Count == 0) return used;
        var feet = shape.Feet;
        float ambient = 1f - _ambience.Darkness;
        _near.Clear();
        for (int i = 0; i < _sources.Count; i++)
        {
            var source = _sources[i];
            float strength = source.Energy * (float)MapLightMath.Falloff(source.Position.DistanceTo(feet) / source.Radius, 0.0);
            if (strength <= 0f || (owner != null && source.Light.GetParent() == owner)) continue;
            if (!source.Light.CastsShadows)
            {
                ambient += strength;
                continue;
            }
            if (owner == null && source.Light.GetParent() is MapLightLayer
                && ShadowMath.IsOwnFlame(source.Position.X - feet.X, source.Position.Y - feet.Y)) return used;
            if (source.WallFoot is { } wallFoot)
            {
                float lit = strength * ShadowMath.InFront(feet.Y, wallFoot);
                ambient += strength - lit;
                strength = lit;
                if (strength <= 0f) continue;
            }
            if (!ShadowMath.Blocked(source.Position.X, source.Position.Y, feet.X, feet.Y - 1f, SolidAt))
                _near.Add((i, strength));
        }

        foreach (var (index, alpha) in ShadowMath.Pick(_near.ConvertAll(n => n.Strength), ambient))
        {
            if (alpha < VisibleAlpha || used >= MaxShadows) continue;
            var source = _sources[_near[index].Source];
            var away = feet - source.Position;
            float distance = away.Length();
            if (distance < 1f) continue;
            if (used == _pool.Count)
            {
                _pool.Add(new CastShadow { Name = $"Shadow{used}" });
                AddChild(_pool[used]);
            }
            _pool[used++].FromLight(shape, away / distance, ShadowMath.Stretch(distance, source.Radius), alpha);
        }
        return used;
    }

    private bool Indoors(Vector2 standing)
    {
        int x = Mathf.FloorToInt(standing.X / MapDocument.TilePixels), y = Mathf.FloorToInt((standing.Y - 1f) / MapDocument.TilePixels);
        return ShadowShape.IsIndoors(_map, x, y);
    }

    private bool SolidAt(int x, int y) => x >= 0 && y >= 0 && x < _map.Width && y < _map.Height && IsSolid(_map[x, y]);
}
