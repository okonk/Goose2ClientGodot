using System;
using System.Collections.Generic;
using Godot;
using Goose2Client.UI;

namespace Goose2Client;

internal static class DragTintSelfTest
{
    private static readonly string[] SlotScenes =
    {
        "res://Scenes/UI/ItemSlot.tscn",
        "res://Scenes/UI/HotbarSlot.tscn",
        "res://Scenes/UI/SpellSlot.tscn",
        "res://Scenes/UI/CustomWindow.tscn"
    };

    public static async System.Threading.Tasks.Task Run(GameManager gm)
    {
        // In-product gate behind a project arg; production with no arg never reaches this.
        await gm.ToSignal(gm.GetTree(), SceneTree.SignalName.ProcessFrame);
        bool failed = false;
        try
        {
            await SelfTestBody(gm);
            GD.Print("[drag_tint_selftest] PASS");
        }
        catch (Exception e)
        {
            failed = true;
            GD.PrintErr($"ERR_drag_tint_selftest: {e.Message}");
        }
        gm.GetTree().Quit(failed ? 1 : 0);
    }

    private static async System.Threading.Tasks.Task SelfTestBody(GameManager gm)
    {
        var tree = gm.GetTree();
        var tint = new Color(0.8f, 0.4f, 0.2f, 0.6f);

        var img = Image.CreateEmpty(4, 4, false, Image.Format.Rgba8);
        img.Fill(new Color(0.2f, 0.6f, 0.9f));
        var texture = ImageTexture.CreateFromImage(img);

        void Assert([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool cond, string msg)
        {
            if (!cond) throw new InvalidOperationException(msg);
        }

        // The engine keeps no public handle on the live drag preview, so find the node the
        // slot published by its material. Skip the icon's own branch: it carries the same
        // material and, while attached, would otherwise always match first.
        TextureRect? FindPreview(Node node, Node skipBranch, Material mark)
        {
            if (ReferenceEquals(node, skipBranch)) return null;
            if (node is TextureRect rect && ReferenceEquals(rect.Material, mark)) return rect;
            foreach (var child in node.GetChildren())
            {
                var found = FindPreview(child, skipBranch, mark);
                if (found != null) return found;
            }
            return null;
        }

        HashSet<ulong> Subtree(Node node)
        {
            var ids = new HashSet<ulong>();
            void Walk(Node n)
            {
                ids.Add(n.GetInstanceId());
                foreach (var child in n.GetChildren()) Walk(child);
            }
            Walk(node);
            return ids;
        }

        var host = new Node { Name = "DragTintSelfTest" };
        gm.AddChild(host);

        foreach (var path in SlotScenes)
        {
            var packed = GD.Load<PackedScene>(path);
            Assert(packed != null, $"{path} did not load");

            var node = packed.Instantiate();
            host.AddChild(node);
            await gm.ToSignal(tree, SceneTree.SignalName.ProcessFrame);

            var slot = FindSlot(node);
            Assert(slot != null, $"{path} has no draggable slot");

            var viewport = slot.GetViewport();
            Assert(viewport != null, $"{path}: the slot is not in a viewport");

            // Fill through the slot's own API so its "is there anything to drag" gate opens,
            // then swap in a self-contained texture: the tint is what this test is about.
            var stats = new ItemStats { GraphicFile = 1, GraphicId = 100, StackSize = 1 };
            switch (slot)
            {
                case ItemSlot item: item.SetItem(stats); break;
                case HotbarSlot hotbar: hotbar.SetItem(stats); break;
                case CustomWindowSlot custom: custom.SetItem(stats); break;
                case SpellSlot spell:
                    spell.SetSpell(new SpellInfo { Name = "DragTintSelftest", GraphicFile = 1, GraphicId = 100 });
                    break;
            }

            var icon = slot.GetNode<TextureRect>("Icon");
            icon.Texture = texture;
            TintMaterial.Apply(icon, texture, tint);
            var source = icon.Material;
            Assert(source is ShaderMaterial, $"{path}: the icon tint did not apply");

            // SetDragPreview only does anything while a drag is live, and the engine parents the
            // preview into the window that owns the slot (not the slot), so snapshot the whole
            // viewport and recognise the published preview as a node that was not there before.
            slot.ForceDrag("drag-tint-selftest", new Control());
            Assert(viewport.GuiIsDragging(), $"{path}: the forced drag did not start");
            var before = Subtree(viewport);

            var data = slot._GetDragData(Vector2.Zero);
            Assert(data.VariantType == Variant.Type.Dictionary, $"{path}: no drag data");
            var kind = data.AsGodotDictionary()["kind"].AsString();
            Assert(kind is "item" or "spell" or "hotbar", $"{path}: unexpected drag kind '{kind}'");

            var preview = FindPreview(viewport, icon, source);
            Assert(preview != null, $"{path}: the drag preview never reached the tree");
            Assert(!before.Contains(preview.GetInstanceId()), $"{path}: the preview was not published by the drag");
            Assert(preview.Texture == texture, $"{path}: the preview lost the icon texture");
            Assert(preview.Material is ShaderMaterial, $"{path}: the preview lost the icon tint material");
            var mat = (ShaderMaterial)preview.Material;
            Assert((Color)mat.GetShaderParameter("tint") == tint, $"{path}: the preview tint colour changed");
            Assert(Mathf.IsEqualApprox((float)mat.GetShaderParameter("mean_lum"), TintMaterial.MeanLuminance(texture)),
                $"{path}: the preview shading parameter changed");

            viewport.GuiCancelDrag();

            CheckGlow(slot, icon, slot is not SpellSlot, stats);

            node.QueueFree();
            await gm.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }

        host.QueueFree();
    }

    private static void CheckGlow(Control slot, Control icon, bool expectGlow, ItemStats plain)
    {
        void Assert([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool cond, string msg)
        {
            if (!cond) throw new InvalidOperationException(msg);
        }

        var glowColor = new Color(0.9f, 0.2f, 0.6f, 1f);
        var colored = new ItemStats { GraphicFile = 1, GraphicId = 100, StackSize = 1, TitleColor = glowColor };

        void SetItem(ItemStats s)
        {
            switch (slot)
            {
                case ItemSlot item: item.SetItem(s); break;
                case HotbarSlot hotbar: hotbar.SetItem(s); break;
                case CustomWindowSlot custom: custom.SetItem(s); break;
            }
        }

        void Clear()
        {
            switch (slot)
            {
                case ItemSlot item: item.ClearItem(); break;
                case HotbarSlot hotbar: hotbar.Clear(); break;
                case CustomWindowSlot custom: custom.ClearItem(); break;
            }
        }

        var fill = slot.GetNodeOrNull<GlowPart>("GlowFill");
        var border = slot.GetNodeOrNull<GlowPart>("GlowBorder");
        if (!expectGlow)
        {
            Assert(fill == null, $"{slot.GetPath()}: a non-item slot has a glow fill");
            Assert(border == null, $"{slot.GetPath()}: a non-item slot has a glow border");
            return;
        }
        Assert(fill != null, $"{slot.GetPath()}: missing glow fill");
        Assert(border != null, $"{slot.GetPath()}: missing glow border");

        int iconIndex = ChildIndex(slot, icon);
        Assert(ReferenceEquals(slot.GetChild(iconIndex - 1), fill), $"{slot.GetPath()}: the glow fill is not directly before the icon");
        Assert(ReferenceEquals(slot.GetChild(iconIndex + 1), border), $"{slot.GetPath()}: the glow border is not directly after the icon");
        var count = slot.GetNodeOrNull<Label>("Count");
        Assert(count == null || ChildIndex(slot, count) > iconIndex + 1, $"{slot.GetPath()}: the count label sits below the glow border");
        // Headless has no way to inject a mouse event into the GUI pipeline; with both glow
        // controls ignoring input, a centre click falls through to the slot as usual.
        Assert(fill.MouseFilter == Control.MouseFilterEnum.Ignore, $"{slot.GetPath()}: the glow fill intercepts mouse input");
        Assert(border.MouseFilter == Control.MouseFilterEnum.Ignore, $"{slot.GetPath()}: the glow border intercepts mouse input");
        Assert(slot.MouseFilter == Control.MouseFilterEnum.Stop, $"{slot.GetPath()}: the slot no longer receives mouse input");

        SetItem(colored);
        Assert(fill.Visible, $"{slot.GetPath()}: the glow fill is hidden for a coloured item");
        Assert(border.Visible, $"{slot.GetPath()}: the glow border is hidden for a coloured item");
        Assert(fill.GlowColor == new Color(glowColor.R, glowColor.G, glowColor.B, 0.2f), $"{slot.GetPath()}: the glow fill colour is wrong");
        Assert(border.GlowColor == glowColor, $"{slot.GetPath()}: the glow border colour is wrong");
        Assert(slot.Size.X > 1f && slot.Size.Y > 1f, $"{slot.GetPath()}: the slot has no size");
        Assert(fill.GetRect() == new Rect2(Vector2.Zero, slot.Size), $"{slot.GetPath()}: the glow fill does not cover the slot");
        Assert(border.GetRect() == new Rect2(Vector2.Zero, slot.Size), $"{slot.GetPath()}: the glow border does not cover the slot");

        var recolor = new Color(0.1f, 0.5f, 0.9f, 1f);
        SetItem(new ItemStats { GraphicFile = 1, GraphicId = 200, StackSize = 1, TitleColor = recolor });
        Assert(fill.Visible, $"{slot.GetPath()}: the glow fill is hidden after a recolour");
        Assert(border.Visible, $"{slot.GetPath()}: the glow border is hidden after a recolour");
        Assert(fill.GlowColor == new Color(recolor.R, recolor.G, recolor.B, 0.2f), $"{slot.GetPath()}: the glow fill kept the old colour");
        Assert(border.GlowColor == recolor, $"{slot.GetPath()}: the glow border kept the old colour");

        SetItem(plain);
        Assert(!fill.Visible, $"{slot.GetPath()}: the glow fill stays visible after an uncoloured item");
        Assert(!border.Visible, $"{slot.GetPath()}: the glow border stays visible after an uncoloured item");

        Clear();
        Assert(!fill.Visible, $"{slot.GetPath()}: the glow fill stays visible after clearing");
        Assert(!border.Visible, $"{slot.GetPath()}: the glow border stays visible after clearing");

        if (slot is HotbarSlot hotbar)
        {
            hotbar.SetItem(colored);
            Assert(fill.Visible && border.Visible, $"{slot.GetPath()}: the glow did not come back with the second coloured item");
            hotbar.SetSpell(new SpellInfo { Name = "GlowSelftest", GraphicFile = 1, GraphicId = 100 });
            Assert(!fill.Visible, $"{slot.GetPath()}: the glow fill survives a spell replacing an item");
            Assert(!border.Visible, $"{slot.GetPath()}: the glow border survives a spell replacing an item");
            hotbar.Clear();
        }
    }

    private static int ChildIndex(Node parent, Node child)
    {
        for (int i = 0; i < parent.GetChildCount(); i++)
            if (parent.GetChild(i) == child)
                return i;
        return -1;
    }

    private static Control? FindSlot(Node node)
    {
        if (node is ItemSlot or HotbarSlot or SpellSlot or CustomWindowSlot)
            return (Control)node;

        foreach (var child in node.GetChildren())
        {
            var found = FindSlot(child);
            if (found != null) return found;
        }

        return null;
    }
}
