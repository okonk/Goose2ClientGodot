using Godot;

namespace Goose2Client.Particles
{
    public partial class FlameSheet : Sprite2D
    {
        [Export] public float IgniteSeconds { get; set; } = 0.5f;
        [Export] public float DieSeconds { get; set; } = 0.8f;

        public bool StartLit { get; set; }

        public bool Dying { get; private set; }

        public float Heat
        {
            // The shader reads heat from the sprite's alpha, so every flame can share one material.
            get => SelfModulate.A;
            private set => SelfModulate = SelfModulate with { A = value };
        }

        public override void _Ready() => Heat = StartLit ? 1f : 0f;

        public void Die() => Dying = true;

        public override void _Process(double delta)
        {
            float target = Dying ? 0f : 1f;
            if (Heat == target) return;
            Heat = Mathf.MoveToward(Heat, target, (float)delta / (Dying ? DieSeconds : IgniteSeconds));
        }
    }
}
