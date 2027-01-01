using System.Collections.Generic;
using Godot;

namespace Goose2Client.Character
{
    public static class BodyContentHeight
    {
        private static readonly Dictionary<(SpriteFrames, StringName, int), (int Height, int Overhang, bool Wide)> Cache = new();

        public static (int Height, int Overhang, bool Wide) Get(SpriteFrames? frames, StringName clip, int anchorHeight)
        {
            if (frames == null || !frames.HasAnimation(clip)) return (0, 0, false);
            var key = (frames, clip, anchorHeight);
            if (Cache.TryGetValue(key, out var cached)) return cached;

            int best = 0, overhang = 0;
            bool wide = false;
            for (int i = 0; i < frames.GetFrameCount(clip); i++)
            {
                if (FrameTextureCache.Get(frames, clip, i) is not AtlasTexture { Atlas: { } atlas } frame) continue;
                var region = (Rect2I)frame.Region;
                var used = atlas.GetImage()?.GetRegion(region).GetUsedRect() ?? default;
                if (used.Size.Y <= 0) continue;
                best = Mathf.Max(best, CharacterAnchor.ContentHeight(anchorHeight, region.Size.Y, used.Position.Y));
                wide |= used.Size.X >= used.Size.Y * 0.9f;
                overhang = Mathf.Max(overhang, CharacterAnchor.Overhang(anchorHeight, region.Size.Y, used.End.Y));
            }
            return Cache[key] = (best, overhang, wide);
        }
    }
}
