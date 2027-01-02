using System.Collections.Generic;
using Godot;

namespace Goose2Client.Map;

/// <summary>Runtime sprite lookup: (sheet, graphic) → AtlasTexture region of the sheet PNG.
/// Replaces Unity's ResourceManager.LoadSprite("{sheet}-{graphic}") / Helpers.GetSprite.
/// Sheets load lazily from res://Assets/Sprites/sheets/{sheet}.png; rects come from the manifest.</summary>
public sealed class SpriteCache
{
    private const string SheetsDir = "res://Assets/Sprites/sheets";
    private const string ManifestPath = "res://Assets/Sprites/manifest.json";
    private const string AnimationsPath = "res://Assets/Sprites/tile-animations.json";

    private readonly SpriteManifest _manifest;
    private readonly TileAnimations _animations;
    private readonly Dictionary<int, Texture2D?> _sheets = new();
    private readonly Dictionary<(int, int), AtlasTexture> _tiles = new();

    // Reads through Godot.FileAccess: the manifest lives in the .pck in an exported
    // build, where a globalized res:// path does not exist on disk.
    public SpriteCache() : this(SpriteManifest.Parse(ResourceText.ReadAll(ManifestPath)), TileAnimations.Parse(ResourceText.ReadAll(AnimationsPath))) { }
    public SpriteCache(SpriteManifest manifest, TileAnimations? animations = null)
    {
        _manifest = manifest;
        _animations = animations ?? TileAnimations.None;
    }

    /// <summary>The AtlasTexture for (sheet, graphic), or null when sheet==0, the manifest has no
    /// such rect, or the PNG is missing.</summary>
    public AtlasTexture? Get(int sheet, int graphic)
    {
        if (sheet == 0) return null;
        var key = (sheet, graphic);
        if (_tiles.TryGetValue(key, out var cached)) return cached;

        if (!_manifest.TryGetRect(sheet, graphic, out var r)) return null;
        var tex = LoadSheet(sheet);
        if (tex == null) return null;

        var atlas = new AtlasTexture { Atlas = tex, Region = new Rect2(r.X, r.Y, r.W, r.H) };
        _tiles[key] = atlas;
        return atlas;
    }

    public (TileAnimation Animation, AtlasTexture[] Frames)? GetAnimation(int sheet, int graphic)
    {
        if (_animations.Get(sheet, graphic) is not { } animation) return null;
        var frames = new AtlasTexture[animation.Frames.Count];
        for (int i = 0; i < frames.Length; i++)
        {
            if (Get(animation.Frames[i].Sheet, animation.Frames[i].Graphic) is not { } frame) return null;
            frames[i] = frame;
        }
        return (animation, frames);
    }

    public (TileAnimation Animation, AtlasTexture Strip)? GetAnimationStrip(int sheet, int graphic)
    {
        if (GetAnimation(sheet, graphic) is not { } found) return null;
        var rects = new List<FrameRect>();
        foreach (var (s, g) in found.Animation.Frames)
        {
            if (s != found.Animation.Frames[0].Sheet || !_manifest.TryGetRect(s, g, out var rect)) return null;
            rects.Add(rect);
        }
        if (!IsStrip(rects))
        {
            GD.PushWarning($"SpriteCache: frames of animated tile {sheet}/{graphic} are not side by side");
            return null;
        }
        var first = rects[0];
        return (found.Animation, new AtlasTexture { Atlas = found.Frames[0].Atlas, Region = new Rect2(first.X, first.Y, first.W * rects.Count, first.H) });
    }

    public static bool IsStrip(IReadOnlyList<FrameRect> rects)
    {
        for (int i = 1; i < rects.Count; i++)
            if (rects[i] != rects[0] with { X = rects[0].X + i * rects[0].W }) return false;
        return rects.Count > 0;
    }

    private Texture2D? LoadSheet(int sheet)
    {
        if (_sheets.TryGetValue(sheet, out var t)) return t;
        var path = $"{SheetsDir}/{sheet}.png";
        var tex = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : null;
        if (tex == null) GD.PushWarning($"SpriteCache: missing sheet PNG {path}");
        _sheets[sheet] = tex;
        return tex;
    }
}
