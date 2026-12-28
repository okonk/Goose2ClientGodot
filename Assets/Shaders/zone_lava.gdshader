shader_type canvas_item;

varying vec2 world;
varying float edge;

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

void vertex() {
    world = VERTEX;
    // Red carries the distance to the zone's border, not a tint; alpha carries the zone's fade.
    edge = COLOR.r;
    COLOR = vec4(1.0, 1.0, 1.0, COLOR.a);
}

void fragment() {
    vec2 p = floor(world);
    // Sample the border distance at the art pixel's centre, or zoomed-in edges get sub-pixel slivers.
    vec2 slope = vec2(dFdx(edge) / dFdx(world.x), dFdy(edge) / dFdy(world.y));
    float inside = edge - dot(fract(world) - 0.5, slope);
    float rim = inside * 16.0 - noise(p * 0.11) * 5.0 - noise(p * 0.4 + 9.0) * 1.5;
    if (rim < 0.0) discard;

    float t = floor(TIME * 8.0) / 8.0;
    vec2 swirl = vec2(noise(p * 0.06 + t * 0.10), noise(p * 0.06 + 40.0 - t * 0.08)) - 0.5;
    vec2 flow = p + swirl * 6.0 + vec2(t * 1.6, 0.0);
    flow.y += flow.x * 0.25;
    float streak = noise(flow * vec2(0.17, 0.42));
    float grain = noise(flow * vec2(0.42, 0.85) + vec2(t * 0.35, 7.0));
    float swell = noise(p * 0.05 + vec2(-t * 0.12, t * 0.09));
    float heat = streak * 0.55 + grain * 0.35 + swell * 0.35 - 0.12;
    heat -= 0.34 * (1.0 - smoothstep(1.0, 7.0, rim));

    vec3 c = vec3(0.588, 0.0, 0.043);
    if (heat > 0.22) c = vec3(0.804, 0.196, 0.008);
    if (heat > 0.42) c = vec3(0.902, 0.400, 0.051);
    if (heat > 0.57) c = vec3(0.968, 0.592, 0.090);
    if (heat > 0.72) c = vec3(1.0, 0.765, 0.235);
    if (rim < 1.6) c = vec3(0.122, 0.098, 0.086);
    COLOR.rgb *= c;
}
