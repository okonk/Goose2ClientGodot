using Godot;
using MapEditor.Core;

namespace Goose2Client.Map;

// Keeps weather out of buildings while their roofs are hidden. With the roofs showing it still falls on them.
public sealed class WeatherShelter
{
    public const string ShaderCode = """
        uniform sampler2D indoors : filter_nearest, repeat_disable, hint_default_black;
        uniform vec2 map_size = vec2(1.0);
        uniform float roofs_open = 0.0;

        float sheltered(vec2 at) {
            return roofs_open * texture(indoors, at / map_size).r;
        }
        """;

    private const string ParticleShaderCode = $$"""
        shader_type canvas_item;
        {{ShaderCode}}
        varying vec2 world;

        void vertex() {
            world = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
        }

        void fragment() {
            COLOR.a *= 1.0 - sheltered(world);
        }
        """;

    private static Shader? _particleShader;

    private ImageTexture? _indoors;
    private Vector2 _mapSize = Vector2.One;

    public bool RoofsOpen { get; set; }

    public static ShaderMaterial ParticleMaterial() => new() { Shader = _particleShader ??= new Shader { Code = ParticleShaderCode } };

    public void Load(MapDocument map)
    {
        var image = Image.CreateEmpty(map.Width, map.Height, false, Image.Format.R8);
        for (int y = 0; y < map.Height; y++)
            for (int x = 0; x < map.Width; x++)
                if (ShadowShape.IsIndoors(map, x, y)) image.SetPixel(x, y, Colors.White);
        _indoors = ImageTexture.CreateFromImage(image);
        _mapSize = new Vector2(map.Width, map.Height) * MapDocument.TilePixels;
    }

    public void ApplyTo(Material? material)
    {
        if (material is not ShaderMaterial shader || _indoors == null) return;
        shader.SetShaderParameter("indoors", _indoors);
        shader.SetShaderParameter("map_size", _mapSize);
        shader.SetShaderParameter("roofs_open", RoofsOpen ? 1f : 0f);
    }
}
