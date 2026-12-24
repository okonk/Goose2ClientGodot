using Godot;

namespace Goose2Client.Map;

public partial class ItemGlow : Sprite2D
{
    private const string ShaderPath = "res://Assets/Shaders/item_glow.gdshader";

    public void Setup(AtlasTexture tex, Color color)
    {
        var atlas = tex.Atlas;
        var region = tex.Region;
        var size = atlas.GetSize();

        Texture = atlas;
        Centered = false;
        TextureFilter = (GetParent() as CanvasItem)?.TextureFilter ?? TextureFilter;
        ShowBehindParent = true;
        RegionEnabled = true;
        var grown = region.Grow(4f);
        var start = new Vector2(Mathf.Max(0f, grown.Position.X), Mathf.Max(0f, grown.Position.Y));
        var end = new Vector2(Mathf.Min(size.X, grown.End.X), Mathf.Min(size.Y, grown.End.Y));
        RegionRect = new Rect2(start, end - start);
        Position = start - region.Position;

        var mat = new ShaderMaterial { Shader = GD.Load<Shader>(ShaderPath) };
        mat.SetShaderParameter("region", ToAtlasUv(region, size));
        mat.SetShaderParameter("glow_rect", ToAtlasUv(RegionRect, size));
        mat.SetShaderParameter("atlas_size", size);
        mat.SetShaderParameter("glow_color", color);
        Material = mat;
    }

    private static Vector4 ToAtlasUv(Rect2 rect, Vector2 size)
        => new(rect.Position.X / size.X, rect.Position.Y / size.Y, rect.Size.X / size.X, rect.Size.Y / size.Y);
}
