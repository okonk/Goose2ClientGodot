using System.Collections.Generic;
using Godot;

namespace Goose2Client.UI
{
    public partial class ItemNameLabel : HBoxContainer
    {
        private const float WordGap = 4f;

        public override void _Ready()
        {
            MouseFilter = MouseFilterEnum.Ignore;
            var applier = UiScaleApplier.Instance;
            if (applier == null)
                return;
            AddThemeConstantOverride("separation", applier.ScaleSize(WordGap));
            applier.FactorChanged += OnFactorChanged;
        }

        public override void _ExitTree()
        {
            if (UiScaleApplier.Instance != null)
                UiScaleApplier.Instance.FactorChanged -= OnFactorChanged;
        }

        private void OnFactorChanged(float factor)
        {
            if (UiScaleApplier.Instance != null)
                AddThemeConstantOverride("separation", UiScaleApplier.Instance.ScaleSize(WordGap));
        }

        public void SetSegments(IReadOnlyList<NameSegment> segments, string suffix = "")
        {
            for (int i = GetChildCount() - 1; i >= 0; i--)
            {
                var child = GetChild(i);
                // RemoveChild before QueueFree: a queued label still counts towards
                // GetCombinedMinimumSize(), which both tooltips read every frame.
                RemoveChild(child);
                child.QueueFree();
            }
            foreach (var segment in segments)
                AddChild(MakeLabel(segment.Text, segment.Color));
            if (!string.IsNullOrEmpty(suffix))
                AddChild(MakeLabel(suffix, null));
        }

        private static Label MakeLabel(string text, Color? color)
        {
            var label = new Label
            {
                Text = text,
                MouseFilter = MouseFilterEnum.Ignore,
            };
            if (color is { } c)
                label.AddThemeColorOverride("font_color", c);
            return label;
        }
    }
}
