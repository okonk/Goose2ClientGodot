using System.Collections.Generic;
using Godot;

namespace Goose2Client.Particles
{
    public static class ParticleEffectLibrary
    {
        private const string EffectDir = "res://Effects/Particles/";
        private static readonly Dictionary<string, PackedScene?> _scenes = new();
        private static readonly HashSet<string> _logged = new();

        public static ParticleEffect? Instantiate(string name, ParticleTargets target)
        {
            if (!ParticleName.IsValid(name) || target == 0 ||
                (target & ~(ParticleTargets.Characters | ParticleTargets.Tiles)) != 0)
            {
                LogBad(name, "invalid name or unsupported target");
                return null;
            }

            var scene = LoadScene(name);
            if (scene == null)
            {
                LogBad(name, "no scene");
                return null;
            }

            var node = scene.Instantiate();
            if (node is not ParticleEffect effect)
            {
                node.Free();
                LogBad(name, "wrong root type");
                return null;
            }

            if ((effect.Targets & target) == 0)
            {
                effect.Free();
                LogBad(name, "unsupported target");
                return null;
            }

            return effect;
        }

        internal static int SceneCount => _scenes.Count;

        public static void Clear()
        {
            _scenes.Clear();
            _logged.Clear();
        }

        private static PackedScene? LoadScene(string name)
        {
            if (!_scenes.TryGetValue(name, out var scene))
            {
                scene = GD.Load<PackedScene>(EffectDir + name + ".tscn");
                _scenes[name] = scene;
            }
            return scene;
        }

        private static void LogBad(string name, string reason)
        {
            if (_logged.Add(name))
                GD.PushError($"ParticleEffectLibrary: {reason} ({name})");
        }
    }
}
