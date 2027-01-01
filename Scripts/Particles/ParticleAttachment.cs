using System;
using System.Collections.Generic;
using Godot;
using Goose2Client.Map;

namespace Goose2Client.Particles
{
    public sealed class ParticleAttachment
    {
        private readonly List<CanvasItem> _layers;
        private readonly List<CpuParticles2D> _particles;
        private readonly List<FlameSheet> _flames;
        private readonly CanvasItem? _ground;
        private readonly CanvasItem? _behind;
        private readonly CanvasItem? _front;
        private readonly ParticleAnchor _anchor;
        private readonly WorldLight? _light;
        private readonly float _lightEnergy;
        private bool _released;
        private bool _freed;
        private bool _visible = true;
        private bool _culled;

        private ParticleAttachment(ParticleAnchor anchor, List<CanvasItem> layers, List<CpuParticles2D> particles, List<FlameSheet> flames, CanvasItem? ground, CanvasItem? behind, CanvasItem? front, WorldLight? light, float lightEnergy)
        {
            _anchor = anchor;
            _layers = layers;
            _particles = particles;
            _flames = flames;
            _ground = ground;
            _behind = behind;
            _front = front;
            _light = light;
            _lightEnergy = lightEnergy;
        }

        public Node2D? Ground => _ground as Node2D;

        public Node2D? Behind => _behind as Node2D;

        public Node2D? Front => _front as Node2D;

        public static ParticleAttachment Attach(ParticleEffect effect, Node2D ground, Node2D behind, Node2D front, bool alreadyRunning)
        {
            var groundLayer = effect.GetNodeOrNull<CanvasItem>("Ground");
            var behindLayer = effect.GetNodeOrNull<CanvasItem>("Behind");
            var frontLayer = effect.GetNodeOrNull<CanvasItem>("Front");
            var light = effect.GetNodeOrNull<CanvasItem>("Light");
            var pointLight = light as WorldLight;
            // ParticleLight computes its own energy every frame from its exports, so its
            // scene-time energy is not the base for presentation scaling.
            var lightEnergy = pointLight is not ParticleLight ? pointLight?.Energy ?? 0.0f : 0.0f;

            var particles = new List<CpuParticles2D>();
            var flames = new List<FlameSheet>();
            foreach (var layer in new[] { groundLayer, behindLayer, frontLayer, light })
                if (layer != null)
                {
                    Collect(layer, particles);
                    Collect(layer, flames);
                }
            foreach (var p in particles)
                p.Preprocess = alreadyRunning ? p.Lifetime : 0.0;
            foreach (var flame in flames)
                flame.StartLit = alreadyRunning;

            var layers = new List<CanvasItem>();
            Move(groundLayer, ground, layers);
            Move(behindLayer, behind, layers);
            Move(frontLayer, front, layers);
            Move(light, front, layers);

            var anchor = effect.Anchor;
            effect.Free();
            return new ParticleAttachment(anchor, layers, particles, flames, groundLayer, behindLayer, frontLayer, pointLight, lightEnergy);
        }

        public void SetAnchorHeight(float height)
        {
            if (_anchor != ParticleAnchor.HpBar)
                return;
            SetY(_behind, height);
            SetY(_front, height);
        }

        public void SetPresentation(bool visible, float alpha)
        {
            if (_freed)
                return;
            _visible = visible;
            foreach (var layer in _layers)
                if (GodotObject.IsInstanceValid(layer))
                    layer.Visible = visible && !_culled;
            foreach (var p in _particles)
                if (GodotObject.IsInstanceValid(p))
                    p.SelfModulate = new Color(1f, 1f, 1f, alpha);
            if (GodotObject.IsInstanceValid(_light))
            {
                if (_light is ParticleLight particleLight)
                    particleLight.SetPresentation(alpha);
                else
                    _light.Energy = _lightEnergy * alpha;
            }
        }

        public void SetCulled(bool culled)
        {
            if (_freed)
                return;
            _culled = culled;
            foreach (var layer in _layers)
                if (GodotObject.IsInstanceValid(layer))
                    layer.Visible = _visible && !culled;
        }

        public void Release()
        {
            if (_released)
                return;
            _released = true;
            foreach (var p in _particles)
                if (GodotObject.IsInstanceValid(p))
                    p.Emitting = false;
            foreach (var flame in _flames)
                if (GodotObject.IsInstanceValid(flame))
                    flame.Die();

            var delay = Delay();
            if (_light is ParticleLight { } particleLight && GodotObject.IsInstanceValid(particleLight))
                particleLight.StartFade(delay);
            var layer = FirstLiveLayer();
            if (delay <= 0.0 || layer == null || layer.GetTree() == null)
            {
                Free();
                return;
            }
            _ = FreeAfter(layer.GetTree(), delay);
        }

        public void Free()
        {
            if (_freed)
                return;
            _freed = true;
            foreach (var layer in _layers)
            {
                if (!GodotObject.IsInstanceValid(layer) || layer.GetParent() == null)
                    continue;
                layer.QueueFree();
            }
        }

        private static void Move(CanvasItem? layer, Node2D container, List<CanvasItem> layers)
        {
            if (layer == null)
                return;
            layer.Owner = null;
            if (layer.GetParent() is { } parent)
                parent.RemoveChild(layer);
            container.AddChild(layer);
            layers.Add(layer);
        }

        private static void Collect<T>(Node layer, List<T> into) where T : Node
        {
            var stack = new Stack<Node>();
            stack.Push(layer);
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                foreach (var child in node.GetChildren())
                {
                    if (child is T match)
                        into.Add(match);
                    else
                        stack.Push(child);
                }
            }
        }

        private static void SetY(CanvasItem? layer, float height)
        {
            if (!GodotObject.IsInstanceValid(layer))
                return;
            if (layer is not Node2D { } node)
                return;
            node.Position = new Vector2(node.Position.X, -height);
        }

        private double Delay()
        {
            double max = 0.0;
            foreach (var p in _particles)
            {
                if (!GodotObject.IsInstanceValid(p) || p.SpeedScale <= 0.0)
                    continue;
                max = Math.Max(max, p.Lifetime / p.SpeedScale);
            }
            foreach (var flame in _flames)
                if (GodotObject.IsInstanceValid(flame))
                    max = Math.Max(max, flame.DieSeconds);
            return max;
        }

        private CanvasItem? FirstLiveLayer()
        {
            foreach (var node in _layers)
                if (GodotObject.IsInstanceValid(node))
                    return node;
            return null;
        }

        private async System.Threading.Tasks.Task FreeAfter(SceneTree tree, double seconds)
        {
            var timer = tree.CreateTimer(seconds);
            await timer.ToSignal(timer, SceneTreeTimer.SignalName.Timeout);
            Free();
        }
    }
}
