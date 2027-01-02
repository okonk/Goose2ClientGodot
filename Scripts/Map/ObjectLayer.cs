using System.Collections.Generic;
using Godot;
using Goose2Client;
using MapEditor.Core;

namespace Goose2Client.Map;

/// <summary>Renders map layer 2 ("Objects 1": trees, building walls, etc.) as individual
/// bottom-anchored Sprite2D nodes so they Y-sort per-object against the characters, which share this
/// node's z_index. Mirrors Unity, where the "Objects 1" tilemap is Individual-mode + BottomLeft sort
/// on the same sorting layer as characters: the player passes in front of an object's base and behind
/// its top. (Flat ground/roof layers use TileMapLayer MapLayer nodes, which can't interleave
/// per-cell with sibling character nodes the way individual Sprite2Ds can.)</summary>
public partial class ObjectLayer : Node2D
{
    private MapDocument _map = null!;
    private int _layer;
    private SpriteCache _cache = null!;
    private readonly Dictionary<(int X, int Y), Sprite2D> _sprites = new();
    private readonly Dictionary<(int X, int Y), (Sprite2D Sprite, TileAnimation Animation, AtlasTexture[] Frames)> _animated = new();

    public void Setup(MapDocument map, int layer, SpriteCache cache)
    {
        _map = map;
        _layer = layer;
        _cache = cache;
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
                RefreshCell(x, y);
    }

    /// <summary>Rebuild a single cell's sprite from current map data (called on TileUpdate).</summary>
    public void RefreshCell(int x, int y)
    {
        if (_sprites.Remove((x, y), out var old))
            old.QueueFree();
        _animated.Remove((x, y));

        var l = _map[x, y].GetLayer(_layer);
        if (l.Graphic == 0) return;                       // empty cell

        var tex = _cache.Get(l.Sheet, l.Graphic);
        if (tex == null) return;

        var animated = _cache.GetAnimation(l.Sheet, l.Graphic);
        if (animated is { } a) tex = a.Frames[a.Animation.FrameAt(Now, x, y)];

        var size = tex.GetSize();
        // Node origin sits at the cell's bottom-center — the Y-sort anchor (the object's footing). The
        // texture is offset up and left so it grows upward from that base, an exact match for
        // MapLayer.DrawCell's top-left placement. Texture filtering is left inherited (project default
        // Nearest), identical to MapLayer.
        var sprite = new Sprite2D
        {
            Texture = tex,
            Centered = false,
            // Explicit Nearest (do not rely on the project default) — pixel art.
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            Offset = new Vector2(-size.X / 2f, -size.Y),
            Position = MapCoords.TileBottomCenter(x, y),
        };
        AddChild(sprite);
        _sprites[(x, y)] = sprite;
        if (animated is { } found) _animated[(x, y)] = (sprite, found.Animation, found.Frames);
    }

    // One shared clock keeps the tiles of a larger picture in step, even when one is replaced later.
    private static double Now => Time.GetTicksMsec() / 1000.0;

    public override void _Process(double delta)
    {
        double now = Now;
        foreach (var ((x, y), (sprite, animation, frames)) in _animated)
            sprite.Texture = frames[animation.FrameAt(now, x, y)];
    }
}
