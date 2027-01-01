shader_type canvas_item;
render_mode unshaded, blend_mul;

uniform vec3 tint = vec3(1.0);

void fragment() {
    vec3 sum = texture(TEXTURE, UV).rgb * 2.0;
    float weight = 2.0;
    for (int ring = 1; ring <= 2; ring++) {
        for (int i = 0; i < 8; i++) {
            float angle = (float(i) + 0.5 * float(ring)) * 0.785398;
            vec2 offset = vec2(cos(angle), sin(angle)) * float(ring) * 1.75;
            float w = ring == 1 ? 1.0 : 0.5;
            sum += texture(TEXTURE, UV + offset * TEXTURE_PIXEL_SIZE).rgb * w;
            weight += w;
        }
    }
    vec3 lit = tint + sum / weight;
    COLOR = vec4(lit / max(1.0, max(lit.r, max(lit.g, lit.b))), 1.0);
}
