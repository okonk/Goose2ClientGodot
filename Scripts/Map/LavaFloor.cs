using System.Collections.Generic;
using System.Linq;
using Godot;
using Goose2Client.Particles;

namespace Goose2Client.Map
{
    public partial class LavaFloor : Node2D
    {
        public const float EdgeReach = 16f;
        private const string ShaderPath = "res://Assets/Shaders/zone_lava.gdshader";
        private const int Step = 4;
        private const int LightBlock = 3;
        private static readonly (int, int)[] Diagonals = [(-1, -1), (1, -1), (-1, 1), (1, 1)];

        private readonly TriangleBatch _batch = new();
        private List<(int X, int Y)> _tiles = new();
        private HashSet<(int X, int Y)> _set = new();

        public void Setup(List<(int X, int Y)> tiles)
        {
            _tiles = tiles;
            _set = tiles.ToHashSet();
            Material = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
            foreach (var centre in LightCentres(tiles))
                AddChild(new ParticleLight
                {
                    Position = centre, Radius = 96, Intensity = 0.8f, LightColor = new Color(1f, 0.45f, 0.15f), Flicker = 0.1f,
                });
        }

        public void StartFade(double seconds)
        {
            foreach (var light in GetChildren().OfType<ParticleLight>())
                light.StartFade(seconds);
        }

        public override void _Draw()
        {
            foreach (var (x, y) in _tiles)
                for (int j = 0; j < MapCoords.TileSize; j += Step)
                    for (int i = 0; i < MapCoords.TileSize; i += Step)
                    {
                        var a = new Vector2(x * MapCoords.TileSize + i, y * MapCoords.TileSize + j);
                        var b = a + new Vector2(Step, 0);
                        var c = a + new Vector2(Step, Step);
                        var d = a + new Vector2(0, Step);
                        _batch.Quad(a, b, c, d, Edge(x, y, a), Edge(x, y, b), Edge(x, y, c), Edge(x, y, d));
                    }
            _batch.Flush(this);
        }

        public static float EdgeDistance(IReadOnlySet<(int X, int Y)> tiles, int x, int y, Vector2 point)
        {
            const float ts = MapCoords.TileSize;
            float left = point.X - x * ts, top = point.Y - y * ts;
            float across = EdgeReach, down = EdgeReach;
            if (!tiles.Contains((x - 1, y))) across = Mathf.Min(across, left);
            if (!tiles.Contains((x + 1, y))) across = Mathf.Min(across, ts - left);
            if (!tiles.Contains((x, y - 1))) down = Mathf.Min(down, top);
            if (!tiles.Contains((x, y + 1))) down = Mathf.Min(down, ts - top);
            float nearest = Mathf.Max(0f, EdgeReach - new Vector2(EdgeReach - across, EdgeReach - down).Length());
            foreach (var (dx, dy) in Diagonals)
                if (!tiles.Contains((x + dx, y + dy)))
                    nearest = Mathf.Min(nearest, point.DistanceTo(new Vector2((x + (dx + 1) / 2) * ts, (y + (dy + 1) / 2) * ts)));
            return nearest;
        }

        public static List<Vector2> LightCentres(IEnumerable<(int X, int Y)> tiles) =>
            tiles.GroupBy(t => (Mathf.FloorToInt(t.X / (float)LightBlock), Mathf.FloorToInt(t.Y / (float)LightBlock)))
                .Select(g => g.Aggregate(Vector2.Zero, (sum, t) => sum + MapCoords.TileCenter(t.X, t.Y)) / g.Count())
                .ToList();

        private Color Edge(int x, int y, Vector2 point) => new(EdgeDistance(_set, x, y, point) / EdgeReach, 0f, 0f);
    }
}
