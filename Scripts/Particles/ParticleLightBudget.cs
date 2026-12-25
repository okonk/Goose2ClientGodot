using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Goose2Client.Particles
{
    public static class ParticleLightBudget
    {
        public const int MaxLights = 32;

        public static HashSet<int> Nearest(IReadOnlyList<Vector2> positions, Vector2 camera, int max = MaxLights)
        {
            // Ties break by index so the chosen set is stable frame to frame.
            var chosen = new HashSet<int>();
            foreach (var index in Enumerable.Range(0, positions.Count)
                .OrderBy(i => (positions[i].DistanceSquaredTo(camera), i))
                .Take(max))
                chosen.Add(index);
            return chosen;
        }
    }
}
