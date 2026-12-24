shader_type canvas_item;
render_mode unshaded;

uniform vec4 region;
uniform vec2 atlas_size;
uniform vec4 glow_color;

const vec2 DIRS[4] = vec2[4](vec2(1.0, 0.0), vec2(-1.0, 0.0), vec2(0.0, 1.0), vec2(0.0, -1.0));

// TEXTURE is only in scope inside fragment(), so the region guard is a macro instead of a helper;
// every sample goes through it so neighbouring atlas icons can never bleed into the glow.
#define IN_REGION(uv) (uv.x >= region.x && uv.y >= region.y && uv.x < region.x + region.z && uv.y < region.y + region.w)
#define ALPHA_AT(uv) (IN_REGION(uv) ? texture(TEXTURE, uv).a : 0.0)

void fragment() {
    vec2 px = 1.0 / atlas_size;
    // Sprite2D region UVs are already in atlas space.
    vec2 uv = UV;

    float a0 = ALPHA_AT(uv);
    float a1 = 0.0;
    float a2 = 0.0;
    float a3 = 0.0;
    for (int i = 0; i < 4; i++)
    {
        vec2 u1 = uv + px * DIRS[i];
        vec2 u2 = uv + 2.0 * px * DIRS[i];
        vec2 u3 = uv + 3.0 * px * DIRS[i];
        a1 = max(a1, ALPHA_AT(u1));
        a2 = max(a2, ALPHA_AT(u2));
        a3 = max(a3, ALPHA_AT(u3));
    }

    float dist = 4.0;
    if (a0 > 0.5) dist = 0.0;
    else if (a1 > 0.5) dist = 1.0;
    else if (a2 > 0.5) dist = 2.0;
    else if (a3 > 0.5) dist = 3.0;

    float glow = clamp(1.0 - (dist - 1.0) / 2.0, 0.0, 1.0);
    glow *= mix(0.65, 1.0, 0.5 + 0.5 * sin(TIME * 2.5));
    glow *= 1.0 - a0;
    COLOR = vec4(glow_color.rgb, glow * glow_color.a);
}
