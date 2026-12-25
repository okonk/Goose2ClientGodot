using System.Linq;
using Godot;

namespace Goose2Client.Particles
{
    public partial class ParticleDirector : Node
    {
        private const int CullPriority = 51;
        private const float CullMargin = 256f;

        private Camera2D _camera = null!;
        private MapManager _mapManager = null!;
        private TileParticleLayer _tiles = null!;

        public override void _EnterTree() => ProcessPriority = CullPriority;

        public void Setup(Camera2D camera, MapManager mapManager, TileParticleLayer tiles)
        {
            _camera = camera;
            _mapManager = mapManager;
            _tiles = tiles;
        }

        public override void _Process(double delta)
        {
            // Must run after MapManager moves the camera this frame (priority 50), or the cull
            // rect and the light budget lag the player by one frame. GetViewportRect is in canvas
            // coordinates and the canvas transform maps world to canvas, so invert it to get the
            // world-space rect; MapManager's ForceUpdateScroll makes the transform fresh for this frame.
            var visible = _camera.GetCanvasTransform().AffineInverse() * _camera.GetViewportRect();
            visible = visible.Grow(CullMargin);
            _tiles.Cull(visible);
            foreach (var c in _mapManager.Characters)
                c.CullParticles(visible);

            // Scoped to this viewport: during a map transition two map sub-views are in the
            // tree at once and each director must budget only its own map's lights.
            var lights = GetTree().GetNodesInGroup(ParticleLight.Group)
                .OfType<ParticleLight>()
                .Where(light => GodotObject.IsInstanceValid(light) && light.Visible
                    && light.GetViewport() == _camera.GetViewport())
                .ToList();
            var positions = lights.Select(light => light.GlobalPosition).ToList();
            var chosen = ParticleLightBudget.Nearest(positions, _camera.GlobalPosition);
            for (var i = 0; i < lights.Count; i++)
                lights[i].Enabled = chosen.Contains(i);
        }
    }
}
