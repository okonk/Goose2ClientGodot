using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Goose2Client.Map;

public sealed record TileAnimation(IReadOnlyList<(int Sheet, int Graphic)> Frames, double Fps, bool Stagger)
{
    public int FrameAt(double seconds, int x, int y)
    {
        long step = (long)Math.Floor(seconds * Fps) + (Stagger ? x * 7 + y * 13 : 0);
        return (int)(step % Frames.Count);
    }
}

public sealed class TileAnimations
{
    public static readonly TileAnimations None = new(new());

    private readonly Dictionary<(int Sheet, int Graphic), TileAnimation> _animations;

    private TileAnimations(Dictionary<(int Sheet, int Graphic), TileAnimation> animations) => _animations = animations;

    public TileAnimation? Get(int sheet, int graphic) => _animations.GetValueOrDefault((sheet, graphic));

    public static TileAnimations Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var animations = new Dictionary<(int Sheet, int Graphic), TileAnimation>();
        foreach (var entry in doc.RootElement.GetProperty("animations").EnumerateArray())
        {
            var frames = entry.GetProperty("frames").EnumerateArray().Select(f => (f[0].GetInt32(), f[1].GetInt32())).ToArray();
            double fps = entry.GetProperty("fps").GetDouble();
            if (frames.Length == 0 || fps <= 0) throw new FormatException("A tile animation needs frames and a positive fps.");
            bool stagger = entry.TryGetProperty("stagger", out var s) && s.GetBoolean();
            animations.Add((entry.GetProperty("sheet").GetInt32(), entry.GetProperty("graphic").GetInt32()), new TileAnimation(frames, fps, stagger));
        }
        return new TileAnimations(animations);
    }
}
