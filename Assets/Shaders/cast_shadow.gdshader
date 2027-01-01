shader_type canvas_item;
render_mode unshaded;

uniform sampler2D group : hint_screen_texture, repeat_disable, filter_linear;
uniform float alpha = 0.5;
uniform bool fades = true;
uniform vec2 tip = vec2(0.0, 40.0);

varying vec2 from_feet;

void vertex() {
    from_feet = VERTEX;
}

void fragment() {
    float along = fades ? clamp(dot(from_feet, tip) / dot(tip, tip), 0.0, 1.0) : 0.4;
    vec2 spread = SCREEN_PIXEL_SIZE * mix(0.3, 1.5, along);
    float sum = 0.0;
    for (int y = -1; y <= 1; y++)
        for (int x = -1; x <= 1; x++)
            sum += textureLod(group, SCREEN_UV + vec2(float(x), float(y)) * 1.7 * spread, 0.0).a;
    COLOR = vec4(0.0, 0.0, 0.0, sum / 9.0 * alpha * (fades ? mix(1.0, 0.25, along) : 1.0));
}
