using System;
using Godot;

namespace Goose2Client.Particles
{
    [Flags]
    public enum ParticleTargets
    {
        Characters = 1,
        Tiles = 2,
    }

    public enum ParticleAnchor
    {
        Feet,
        HpBar,
    }

    public partial class ParticleEffect : Node2D
    {
        [Export(PropertyHint.Flags, "Characters,Tiles")] public ParticleTargets Targets { get; set; }
        [Export] public ParticleAnchor Anchor { get; set; }
    }
}
