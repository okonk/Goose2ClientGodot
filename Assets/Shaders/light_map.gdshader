shader_type canvas_item;
render_mode unshaded, blend_mul;

uniform sampler2D light : hint_screen_texture, repeat_disable, filter_linear;

void fragment() {
    vec3 sum = texture(light, SCREEN_UV).rgb * 2.0;
    float weight = 2.0;
    for (int ring = 1; ring <= 2; ring++) {
        for (int i = 0; i < 8; i++) {
            float angle = (float(i) + 0.5 * float(ring)) * 0.785398;
            vec2 offset = vec2(cos(angle), sin(angle)) * float(ring) * 3.5;
            float w = ring == 1 ? 1.0 : 0.5;
            sum += texture(light, SCREEN_UV + offset * SCREEN_PIXEL_SIZE).rgb * w;
            weight += w;
        }
    }
    COLOR = vec4(sum / weight, 1.0);
}
