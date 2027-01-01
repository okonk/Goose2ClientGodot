using System.Collections.Generic;
using System.Linq;
using Godot;
using MapEditor.Core;

namespace Goose2Client.Map;

// Offsets run from the feet to each texture's centre.
public sealed record ShadowShape(Vector2 Feet, float Height, IReadOnlyList<(Texture2D Texture, Vector2 Offset)> Frames, bool Low = false, bool Broad = false, Vector2? Box = null)
{
    private const int ObjectLayer = 2;
    private const int FootRows = 4;
    private const float CharacterFootLift = 3f;
    private const int LowProp = 40;
    private const float LowPropRise = 0.4f;
    private const int LargestPile = 6;
    private const float BoxFill = 0.95f;
    private const float BoxDepth = 0.25f;

    // Whole art stays clear of its tile's edges; art that runs off them is one piece of a wall or larger object.
    private readonly record struct Art(Vector2 Base, int Rise, bool Low, bool Whole, Vector2? Box);

    private static readonly Dictionary<(int Sheet, int Graphic), Art?> Arts = new();

    public static ShadowShape Of(Character.Character character)
    {
        var (groundY, height, broad, frames) = character.Shadow(CharacterFootLift);
        return new ShadowShape(character.Position + new Vector2(0, groundY), Mathf.Max(height, 32), frames, Broad: broad);
    }

    public static List<ShadowShape> Props(MapDocument map, SpriteCache cache)
    {
        var props = new List<ShadowShape>();
        Art? ArtAt(int x, int y)
        {
            var layer = map[x, y].GetLayer(ObjectLayer);
            if (layer.Graphic == 0) return null;
            if (!Arts.TryGetValue((layer.Sheet, layer.Graphic), out var art))
                Arts[(layer.Sheet, layer.Graphic)] = art = cache.Get(layer.Sheet, layer.Graphic) is { } texture ? Measure(texture) : null;
            return art;
        }

        (Texture2D Texture, Vector2 Corner) Place(int x, int y)
        {
            var layer = map[x, y].GetLayer(ObjectLayer);
            var texture = cache.Get(layer.Sheet, layer.Graphic)!;
            return (texture, MapCoords.TileBottomCenter(x, y) - new Vector2(texture.GetWidth() / 2f, texture.GetHeight()));
        }

        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
                if (StandsAlone(map, x, y) && ArtAt(x, y) is { Low: false } art)
                {
                    var (texture, corner) = Place(x, y);
                    props.Add(new ShadowShape(corner + art.Base, art.Rise - (art.Box?.Y ?? 0f), new[] { (texture, texture.GetSize() / 2f - art.Base) }, Box: art.Box));
                }

        foreach (var pile in Piles(map, (x, y) => map[x, y].IsBlocked && ArtAt(x, y) is { Low: true, Whole: true }))
        {
            var placed = pile.ConvertAll(t => (Art: ArtAt(t.X, t.Y)!.Value, Sprite: Place(t.X, t.Y)));
            var feet = new Vector2(
                placed.Average(p => p.Sprite.Corner.X + p.Art.Base.X),
                placed.Average(p => p.Sprite.Corner.Y + p.Art.Base.Y));
            props.Add(new ShadowShape(feet, placed.Max(p => p.Art.Rise) * LowPropRise,
                placed.ConvertAll(p => (p.Sprite.Texture, p.Sprite.Corner + p.Sprite.Texture.GetSize() / 2f - feet)), true));
        }
        return props;
    }

    // Touching props share one shadow so the overlaps do not show.
    public static List<List<(int X, int Y)>> Piles(MapDocument map, System.Func<int, int, bool> isLowProp)
    {
        var piles = new List<List<(int X, int Y)>>();
        var seen = new HashSet<(int, int)>();
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
            {
                if (seen.Contains((x, y)) || !isLowProp(x, y)) continue;
                var pile = new List<(int X, int Y)> { (x, y) };
                seen.Add((x, y));
                for (int i = 0; i < pile.Count; i++)
                    foreach (var (nx, ny) in new[] { (pile[i].X + 1, pile[i].Y), (pile[i].X, pile[i].Y + 1), (pile[i].X - 1, pile[i].Y), (pile[i].X, pile[i].Y - 1) })
                        if (pile.Count < LargestPile && nx >= 0 && ny >= 0 && nx < map.Width && ny < map.Height
                            && isLowProp(nx, ny) && seen.Add((nx, ny)))
                            pile.Add((nx, ny));
                piles.Add(pile);
            }
        return piles;
    }

    // Roofs stick out past the walls by a tile on each side, where the ground is still outdoors.
    public static bool IsIndoors(MapDocument map, int x, int y) =>
        x > 0 && y >= 0 && x < map.Width - 1 && y < map.Height && map[x - 1, y].IsRoof && map[x, y].IsRoof && map[x + 1, y].IsRoof;

    public static List<Rect2> Roofs(MapDocument map, Rect2 area)
    {
        const int tile = MapDocument.TilePixels;
        var roofs = new List<Rect2>();
        int left = Mathf.Max(0, Mathf.FloorToInt(area.Position.X / tile)), right = Mathf.Min(map.Width, Mathf.CeilToInt(area.End.X / tile));
        int top = Mathf.Max(0, Mathf.FloorToInt(area.Position.Y / tile)), bottom = Mathf.Min(map.Height, Mathf.CeilToInt(area.End.Y / tile));
        for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++)
            {
                int start = x;
                while (x < right && IsIndoors(map, x, y)) x++;
                if (x > start) roofs.Add(new Rect2(start * tile, y * tile, (x - start) * tile, tile));
            }
        return roofs;
    }

    // Walls and buildings are laid as touching pieces of one sheet; a shadow per piece would show the seams.
    public static bool StandsAlone(MapDocument map, int x, int y)
    {
        var art = map[x, y].GetLayer(ObjectLayer);
        if (art.Graphic == 0) return false;
        bool Joined(int nx, int ny) => nx >= 0 && ny >= 0 && nx < map.Width && ny < map.Height
            && map[nx, ny].GetLayer(ObjectLayer) is { Graphic: not 0 } other && other.Sheet == art.Sheet;
        return !Joined(x - 1, y) && !Joined(x + 1, y) && !Joined(x, y - 1) && !Joined(x, y + 1);
    }

    // A light hung on a wall front shines from the foot of that wall, and only forwards.
    public static float? WallFoot(MapDocument map, int x, int y)
    {
        if (!IsWallFront(map, x, y)) return null;
        int top = y, bottom = y;
        while (IsWallFront(map, x, top - 1)) top--;
        while (IsWallFront(map, x, bottom + 1)) bottom++;
        return top > 0 && LightShadows.IsSolid(map[x, top - 1]) ? (bottom + 1) * MapDocument.TilePixels : null;
    }

    private static bool IsWallFront(MapDocument map, int x, int y)
    {
        if (x < 0 || y < 0 || x >= map.Width || y >= map.Height) return false;
        var tile = map[x, y];
        var art = tile.GetLayer(ObjectLayer);
        bool Joined(int nx) => nx >= 0 && nx < map.Width
            && map[nx, y].GetLayer(ObjectLayer) is { Graphic: not 0 } other && other.Sheet == art.Sheet;
        return tile.IsBlocked && !LightShadows.IsSolid(tile) && art.Graphic != 0 && (Joined(x - 1) || Joined(x + 1));
    }

    private static Art? Measure(Texture2D texture)
    {
        if (texture.GetImage() is not { } image || image.IsEmpty()) return null;
        if (image.IsCompressed()) image.Decompress();
        var used = image.GetUsedRect();
        if (used.Size.X == 0 || used.Size.Y == 0) return null;
        int left = used.End.X, right = used.Position.X;
        for (int y = Mathf.Max(used.Position.Y, used.End.Y - FootRows); y < used.End.Y; y++)
            for (int x = used.Position.X; x < used.End.X; x++)
                if (image.GetPixel(x, y).A > 0.5f)
                {
                    left = Mathf.Min(left, x);
                    right = Mathf.Max(right, x + 1);
                }
        if (right <= left) return null;

        int OnColumn(int x) => Enumerable.Range(0, image.GetHeight()).Count(y => image.GetPixel(x, y).A > 0.5f);
        int onTop = Enumerable.Range(0, image.GetWidth()).Count(x => image.GetPixel(x, 0).A > 0.5f);
        bool whole = OnColumn(0) <= used.Size.Y / 4 && OnColumn(image.GetWidth() - 1) <= used.Size.Y / 4 && onTop <= used.Size.X / 2;
        bool low = used.Size.Y <= LowProp && used.Size.X >= used.Size.Y * 0.7f;
        int filled = Enumerable.Range(used.Position.X, used.Size.X).Sum(OnColumn);
        bool box = !low && used.Size.X >= used.Size.Y * 0.7f && filled >= used.Size.X * used.Size.Y * BoxFill;
        return new Art(new Vector2((left + right) / 2f, used.End.Y - 2), used.Size.Y, low, whole,
            box ? new Vector2(used.Size.X, used.Size.Y * BoxDepth) : null);
    }
}
