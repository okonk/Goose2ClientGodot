shader_type canvas_item;

uniform float height = 64.0;

varying vec2 world;
varying flat float row;
varying flat float heat;

void vertex() {
    world = (MODEL_MATRIX * vec4(VERTEX, 0.0, 1.0)).xy;
    row = floor((MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).y / 32.0 + 0.5);
    heat = COLOR.a;
}

float hash(vec2 p) {
    p = fract(p * vec2(0.1031, 0.1030));
    p += dot(p, p.yx + 33.33);
    return fract((p.x + p.y) * p.x);
}

float noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), f.x),
               mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), f.x), f.y);
}

void fragment() {
    float t = floor(TIME * 15.0) / 15.0;
    vec2 p = floor(world);
    float up = floor((1.0 - UV.y) * height) / height;
    float sway = (noise(vec2(p.x * 0.03 + row * 7.0, t * 1.3)) - 0.5) * 20.0 * up;
    vec2 q = vec2(p.x + sway, up * height);
    float big = noise(vec2(q.x * 0.085 + row * 13.7, q.y * 0.045 - t * 2.3));
    float mid = noise(vec2(q.x * 0.19 + row * 5.1, q.y * 0.085 - t * 3.9));
    float fine = noise(vec2(q.x * 0.38, q.y * 0.17 - t * 5.6));
    float n = big * 0.52 + mid * 0.33 + fine * 0.15;
    float tongue = 0.36 + 0.64 * pow(noise(vec2(q.x * 0.13 + row * 3.3, t * 1.9 - up * 1.2)), 0.85);
    float v = n * 1.15 + 0.58 - up * 0.78 / tongue - smoothstep(0.62, 0.98, up) * 0.75 - (1.0 - heat) * (0.25 + up * 2.6);
    float foot = smoothstep(0.0, 0.09, up + (fine - 0.5) * 0.08);
    v *= mix(0.72, 1.0, foot);
    vec4 c = vec4(0.0);
    if (v > 0.34) c = vec4(0.55, 0.09, 0.06, 0.75);
    if (v > 0.42) c = vec4(0.84, 0.20, 0.06, 1.0);
    if (v > 0.56) c = vec4(0.97, 0.43, 0.08, 1.0);
    if (v > 0.72) c = vec4(1.0, 0.69, 0.18, 1.0);
    if (v > 0.90) c = vec4(1.0, 0.91, 0.52, 1.0);
    if (heat <= 0.0) c.a = 0.0;
    if (up < 0.03 && fine < 0.45) c.a = 0.0;
    COLOR = c;
}
