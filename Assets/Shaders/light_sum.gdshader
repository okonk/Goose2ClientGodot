shader_type canvas_item;
render_mode unshaded, blend_add;

// Vulkan turns vertex colours linear in an HDR viewport and OpenGL does not. The light map adds up sRGB values.
vec3 to_srgb(vec3 c) {
    return mix(1.055 * pow(c, vec3(1.0 / 2.4)) - 0.055, c * 12.92, lessThan(c, vec3(0.0031308)));
}

varying vec4 tone;

void vertex() {
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
    tone = COLOR;
#else
    tone = vec4(to_srgb(COLOR.rgb), COLOR.a);
#endif
}

void fragment() {
    COLOR = tone * texture(TEXTURE, UV);
}
