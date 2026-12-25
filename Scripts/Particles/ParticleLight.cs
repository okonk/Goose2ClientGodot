using System;
using Godot;
using Goose2Client.Map;

namespace Goose2Client.Particles
{
    public partial class ParticleLight : PointLight2D
    {
        public const string Group = "ParticleLights";
        private const float TextureRadius = 128f;

        [Export]
        public int Radius { get; set; }

        [Export]
        public float Intensity { get; set; }

        [Export]
        public Color LightColor { get; set; }

        [Export]
        public float Flicker { get; set; }

        private int _seed;
        private double _time;
        private float _alpha = 1f;
        private float _fade = 1f;
        private double _fadeRemaining;
        private double _fadeTotal;

        public override void _Ready()
        {
            _seed = (int)GetInstanceId();
            Texture = GD.Load<Texture2D>("res://Assets/Textures/light_gradient.png");
            BlendMode = BlendModeEnum.Add;
            TextureScale = Radius * (float)MapEditor.Core.MapLightMath.Reach / TextureRadius;
            Rotation = (float)MapEditor.Core.MapLightMath.Rotation(_seed);
            Color = LightColor;
            Energy = 0;
            LightMapOverlay.Target(this);
        }

        public override void _EnterTree()
        {
            if (!IsInGroup(Group))
                AddToGroup(Group);
        }

        public override void _ExitTree()
        {
            if (IsInGroup(Group))
                RemoveFromGroup(Group);
        }

        public override void _Process(double delta)
        {
            _time += delta;
            if (_fadeTotal > 0.0)
            {
                _fadeRemaining = Math.Max(0.0, _fadeRemaining - delta);
                _fade = (float)(_fadeRemaining / _fadeTotal);
            }

            // Owns its ambience via the map root, not GameManager.CurrentMapManager: during a
            // map transition two maps coexist and CurrentMapManager names only one of them.
            float darkness = 0f;
            for (var a = GetParent(); a != null; a = a.GetParent())
            {
                if (a is MapManager { Ambience: { } ambience })
                {
                    darkness = ambience.Darkness;
                    break;
                }
            }
            // Modulate does not dim a Light2D, so the presentation alpha and the release fade
            // are multiplied into the energy explicitly.
            Energy = Intensity * darkness * (float)MapEditor.Core.MapLightMath.FlickerFactor(Flicker, _time, _seed) * _alpha * _fade;
        }

        public void SetPresentation(float alpha) => _alpha = alpha;

        public void StartFade(double seconds)
        {
            if (seconds <= 0.0)
            {
                _fade = 0f;
                _fadeRemaining = 0.0;
                _fadeTotal = 0.0;
                return;
            }

            _fade = 1f;
            _fadeTotal = seconds;
            _fadeRemaining = seconds;
        }
    }
}
