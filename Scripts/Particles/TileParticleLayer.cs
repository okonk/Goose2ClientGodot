using System.Collections.Generic;
using Godot;
using Goose2Client.Map;
using MapEditor.Core;

namespace Goose2Client.Particles
{
    public sealed class TileParticleLayer
    {
        private sealed class Containers
        {
            public Node2D Front = null!;
            public Node2D Behind = null!;
        }

        private readonly MapDocument _map;
        private readonly Node2D _effects;
        private readonly Node2D _ground;
        private readonly ParticleBook<(int, int, string)> _book = new();
        private readonly Dictionary<(int, int, string), ParticleAttachment> _live = new();
        private readonly Dictionary<(int, int), Containers> _containers = new();
        private ulong _dsmMsec;
        private bool _dsmSeen;

        public TileParticleLayer(MapDocument map, Node2D effects, Node2D owner)
        {
            _map = map;
            _effects = effects;
            _ground = new Node2D { Name = "TileParticleGround", ZIndex = 13, ZAsRelative = false };
            owner.AddChild(_ground);
        }

        public void NoteDsm()
        {
            _dsmSeen = true;
            _dsmMsec = Time.GetTicksMsec();
        }

        public void AddTile(int x, int y, string name, long remainingMs)
        {
            if (remainingMs < -1) return;
            if (x < 0 || x >= _map.Width || y < 0 || y >= _map.Height) return;
            var key = (x, y, name);
            ulong now = Time.GetTicksMsec();
            if (_live.ContainsKey(key))
            {
                _book.Set(key, now, remainingMs);
                return;
            }

            var effect = ParticleEffectLibrary.Instantiate(name, ParticleTargets.Tiles);
            if (effect == null) return;

            var (front, behind) = ContainersFor(x, y);
            // Pre-DSM effects are initial-map state already running server-side; post-DSM ones
            // arrive a round trip after the map, so only 500 ms after a DSM still counts.
            bool alreadyRunning = !_dsmSeen || now - _dsmMsec < 500;
            var attachment = ParticleAttachment.Attach(effect, _ground, behind, front, alreadyRunning);
            if (attachment.Behind is { } behindLayer)
                behindLayer.Position += new Vector2(0, 1);
            if (attachment.Ground is { } groundLayer)
                groundLayer.Position = MapCoords.TileBottomCenter(x, y);
            _live[key] = attachment;
            _book.Set(key, now, remainingMs);
        }

        public void RemoveTile(int x, int y, string name)
        {
            var key = (x, y, name);
            if (_live.Remove(key, out var attachment))
                attachment.Release();
            _book.Remove(key);
        }

        public void Tick()
        {
            foreach (var key in _book.TakeExpired(Time.GetTicksMsec()))
                if (_live.Remove(key, out var attachment))
                    attachment.Release();
        }

        public void Cull(Rect2 visible)
        {
            foreach (var kv in _live)
                kv.Value.SetCulled(!visible.HasPoint(MapCoords.TileBottomCenter(kv.Key.Item1, kv.Key.Item2)));
        }

        public void Free()
        {
            foreach (var attachment in _live.Values)
                attachment.Free();
            _live.Clear();
            foreach (var c in _containers.Values)
            {
                c.Front.QueueFree();
                c.Behind.QueueFree();
            }
            _containers.Clear();
            if (GodotObject.IsInstanceValid(_ground))
                _ground.QueueFree();
        }

        private (Node2D Front, Node2D Behind) ContainersFor(int x, int y)
        {
            if (_containers.TryGetValue((x, y), out var c))
                return (c.Front, c.Behind);
            var bottom = MapCoords.TileBottomCenter(x, y);
            c = new Containers
            {
                Front = new Node2D { Name = $"TileFront({x},{y})", Position = bottom },
                // 1px above the tile bottom: Y-sorts behind a character standing on the tile but in
                // front of the row to the north (whose bottom is 31px lower).
                Behind = new Node2D { Name = $"TileBehind({x},{y})", Position = bottom - new Vector2(0, 1) },
            };
            _effects.AddChild(c.Front);
            _effects.AddChild(c.Behind);
            _containers[(x, y)] = c;
            return (c.Front, c.Behind);
        }
    }
}
