using Godot;

namespace Goose2Client.UI
{
    public partial class SlotGlow
    {
        private readonly GlowPart _fill;
        private readonly GlowPart _border;

        public static SlotGlow Attach(Control slot, Control icon)
        {
            var fill = new GlowPart
            {
                Name = "GlowFill",
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };
            var border = new GlowPart
            {
                Name = "GlowBorder",
                Border = true,
                MouseFilter = Control.MouseFilterEnum.Ignore,
            };

            // Fill goes before the icon, border after it: fill ends up below the icon (above any
            // background) and border below the count, hotbar number and cooldown overlay.
            int iconIndex = ChildIndex(slot, icon);
            slot.AddChild(fill);
            slot.MoveChild(fill, iconIndex);
            slot.AddChild(border);
            slot.MoveChild(border, iconIndex + 2);

            return new SlotGlow(fill, border);
        }

        public void SetColor(Color? color)
        {
            bool visible = color != null;
            if (color is { } c)
            {
                _fill.GlowColor = new Color(c.R, c.G, c.B, 0.2f);
                _border.GlowColor = c;
            }
            _fill.Visible = visible;
            _border.Visible = visible;
            // Godot caches _Draw commands, so an in-place recolour of an already-visible
            // part keeps the old colour until some unrelated invalidation happens.
            _fill.QueueRedraw();
            _border.QueueRedraw();
        }

        private static int ChildIndex(Node parent, Node child)
        {
            for (int i = 0; i < parent.GetChildCount(); i++)
                if (parent.GetChild(i) == child)
                    return i;
            return -1;
        }

        private SlotGlow(GlowPart fill, GlowPart border)
        {
            _fill = fill;
            _border = border;
        }
    }

    public partial class GlowPart : Control
    {
        public Color GlowColor { get; set; }
        public bool Border { get; set; }

        private float _width = 1f;
        private UiScaleApplier? _applier;

        public override void _Ready()
        {
            SetAnchorsPreset(LayoutPreset.FullRect, keepOffsets: false);
            var applier = UiScaleApplier.Instance;
            if (applier != null)
            {
                _applier = applier;
                _width = applier.ScaleSize(1);
                applier.FactorChanged += OnFactorChanged;
            }
            QueueRedraw();
        }

        public override void _ExitTree()
        {
            if (_applier != null)
            {
                _applier.FactorChanged -= OnFactorChanged;
                _applier = null;
            }
        }

        private void OnFactorChanged(float factor)
        {
            if (UiScaleApplier.Instance == null)
                return;
            _width = UiScaleApplier.Instance.ScaleSize(1);
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (Border)
            {
                var r = GetRect();
                var size = new Vector2(_width, _width);
                DrawRect(new Rect2(r.Position + size * 0.5f, r.Size - size), GlowColor, filled: false, width: _width);
            }
            else
                DrawRect(GetRect(), GlowColor);
        }
    }
}
