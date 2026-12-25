using System.Collections.Generic;
using Godot;

namespace Goose2Client.Particles
{
    public sealed class CharacterParticleHost
    {
        private const int DefaultAnchorHeight = 48;

        private readonly Node2D _ground;
        private readonly Node2D _behind;
        private readonly Node2D _front;
        private readonly ParticleBook<string> _book = new();
        private readonly Dictionary<string, ParticleAttachment> _live = new();
        private readonly ulong _spawnMsec;
        private float _anchorHeight = DefaultAnchorHeight;
        private bool _visible = true;
        private float _alpha = 1f;

        public CharacterParticleHost(Node2D ground, Node2D behind, Node2D front, ulong spawnMsec)
        {
            _ground = ground;
            _behind = behind;
            _front = front;
            _spawnMsec = spawnMsec;
        }

        public void AddParticle(string name, long remainingMs)
        {
            if (remainingMs < -1) return;
            if (!GodotObject.IsInstanceValid(_ground)) return;

            ulong now = Time.GetTicksMsec();
            if (_live.ContainsKey(name))
            {
                _book.Set(name, now, remainingMs);
                return;
            }

            var effect = ParticleEffectLibrary.Instantiate(name, ParticleTargets.Characters);
            if (effect == null) return;

            bool alreadyRunning = now - _spawnMsec < 500;
            var attachment = ParticleAttachment.Attach(effect, _ground, _behind, _front, alreadyRunning);
            attachment.SetAnchorHeight(_anchorHeight);
            attachment.SetPresentation(_visible, _alpha);
            _live[name] = attachment;
            _book.Set(name, now, remainingMs);
        }

        public void RemoveParticle(string name)
        {
            if (_live.Remove(name, out var attachment))
                attachment.Release();
            _book.Remove(name);
        }

        public void Tick()
        {
            foreach (var name in _book.TakeExpired(Time.GetTicksMsec()))
                if (_live.Remove(name, out var attachment))
                    attachment.Release();
        }

        public void SetAnchorHeight(float height)
        {
            _anchorHeight = height;
            foreach (var a in _live.Values)
                a.SetAnchorHeight(height);
        }

        public void SetPresentation(bool visible, float alpha)
        {
            _visible = visible;
            _alpha = alpha;
            foreach (var a in _live.Values)
                a.SetPresentation(visible, alpha);
        }

        public void Cull(Vector2 position, Rect2 visible)
        {
            bool inView = visible.HasPoint(position);
            foreach (var a in _live.Values)
                a.SetCulled(!inView);
        }

        public void Free()
        {
            foreach (var a in _live.Values)
                a.Free();
            _live.Clear();
        }
    }
}
