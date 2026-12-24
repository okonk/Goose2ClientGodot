using System;
using Godot;
using Goose2Client.Map;

namespace Goose2Client;

internal static class ItemGlowSelfTest
{
    public static async System.Threading.Tasks.Task Run(GameManager gm)
    {
        // In-product gate behind a project arg; production with no arg never reaches this.
        await gm.ToSignal(gm.GetTree(), SceneTree.SignalName.ProcessFrame);
        bool failed = false;
        try
        {
            await SelfTestBody(gm);
            GD.Print("[item_glow_selftest] PASS");
        }
        catch (Exception e)
        {
            failed = true;
            GD.PrintErr($"ERR_item_glow_selftest: {e.Message}");
        }
        gm.GetTree().Quit(failed ? 1 : 0);
    }

    private static async System.Threading.Tasks.Task SelfTestBody(GameManager gm)
    {
        var tree = gm.GetTree();

        void Assert([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool cond, string msg)
        {
            if (!cond) throw new InvalidOperationException(msg);
        }

        var img = Image.CreateEmpty(16, 16, false, Image.Format.Rgba8);
        img.Fill(new Color(0, 0, 0, 0));
        for (var y = 4; y < 12; y++)
            for (var x = 4; x < 12; x++)
                img.SetPixel(x, y, new Color(1, 1, 1, 1));
        var atlas = ImageTexture.CreateFromImage(img);
        var region = new Rect2(4, 4, 8, 8);
        var tex = new AtlasTexture { Atlas = atlas, Region = region };

        var host = new Node { Name = "ItemGlowSelfTest" };
        gm.AddChild(host);

        var bare = new MapItem { Name = "BareItem" };
        host.AddChild(bare);
        bare.Setup(tex, 0, 0, Colors.White, null);
        Assert(bare.GetNodeOrNull<ItemGlow>("Glow") == null, "item without a glow colour has an ItemGlow child");

        var color = new Color(0.9f, 0.5f, 0.1f, 1f);
        var item = new MapItem { Name = "GlowItem" };
        host.AddChild(item);
        item.Setup(tex, 0, 0, Colors.White, color);

        var glow = item.GetNodeOrNull<ItemGlow>("Glow");
        Assert(glow != null, "item with a glow colour has no ItemGlow child");
        Assert(glow.ShowBehindParent, "glow is not drawn behind its parent");
        Assert(!glow.Centered, "glow should not be centered");
        Assert(glow.Position == new Vector2(-4, -4), $"glow position {glow.Position} != (-4, -4)");
        Assert(glow.RegionEnabled, "glow region is not enabled");
        Assert(glow.RegionRect == new Rect2(0, 0, 16, 16), $"glow region {glow.RegionRect} != (0,0,16,16)");
        Assert(ReferenceEquals(glow.Texture, atlas), "glow texture is not the item's atlas");
        Assert(glow.TextureFilter == item.TextureFilter, "glow texture filter differs from the item's");

        var mat = glow.Material as ShaderMaterial;
        Assert(mat != null, "glow has no ShaderMaterial");
        Assert(mat.Shader != null, "glow material has no shader");
        Assert(mat.Shader.Code.Contains("render_mode unshaded"), "glow shader is not unshaded");
        Assert(mat.Shader.Code.Contains("sin(TIME * 2.5)"), "glow shader lost its pulse");
        Assert(mat.Shader.Code.Contains("vec2 uv = UV;"), "glow shader remaps UVs that are already in atlas space");
        var uv = new Vector4(4f / 16f, 4f / 16f, 8f / 16f, 8f / 16f);
        Assert((Vector4)mat.GetShaderParameter("region") == uv, $"region uniform {mat.GetShaderParameter("region")} != {uv}");
        Assert((Color)mat.GetShaderParameter("glow_color") == color, "glow_color uniform changed");

        item.QueueFree();
        await gm.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Assert(!GodotObject.IsInstanceValid(item), "item was not freed");
        Assert(!GodotObject.IsInstanceValid(glow), "freeing the item did not free its glow");

        var edgeImg = Image.CreateEmpty(32, 32, false, Image.Format.Rgba8);
        edgeImg.Fill(new Color(0, 0, 0, 0));
        for (var y = 8; y < 24; y++)
            for (var x = 2; x < 18; x++)
                edgeImg.SetPixel(x, y, new Color(1, 1, 1, 1));
        var edgeAtlas = ImageTexture.CreateFromImage(edgeImg);
        var edgeTex = new AtlasTexture { Atlas = edgeAtlas, Region = new Rect2(2, 8, 16, 16) };

        var edge = new MapItem { Name = "EdgeGlowItem" };
        host.AddChild(edge);
        edge.Setup(edgeTex, 0, 0, Colors.White, color);

        var edgeGlow = edge.GetNodeOrNull<ItemGlow>("Glow");
        Assert(edgeGlow != null, "edge item has no ItemGlow child");
        Assert(edgeGlow.RegionRect == new Rect2(0, 4, 22, 24), $"edge glow region {edgeGlow.RegionRect} != clamped (0,4,22,24)");
        Assert(edgeGlow.Position == new Vector2(-2, -4), $"edge glow position {edgeGlow.Position} != compensated (-2, -4)");

        edge.QueueFree();
        host.QueueFree();
    }
}
