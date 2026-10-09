shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float wave : hint_range(0.0, 1.0) = 0.0;
uniform float front : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec3 tint = vec3(0.48, 0.76, 1.0);
uniform vec2 radial_dir = vec2(1.0, 0.0);
uniform vec2 map_origin = vec2(0.0);
uniform float tile_scale = 96.0;
uniform float max_ring = 2.0;
uniform float spread = 0.0;
uniform bool released = false;
varying vec2 local_position;

void vertex() {
    local_position = VERTEX;
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

float noise21(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
               mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0)), f.x), f.y);
}

float turbulence(vec2 p) {
    float n = noise21(p) * 0.56;
    p = p * 2.07 + vec2(13.7, 5.1);
    n += noise21(p) * 0.29;
    p = p * 2.13 + vec2(2.4, 17.9);
    return n + noise21(p) * 0.15;
}

void fragment() {
    // All carriers share one center, one seed and one moving phase. Exact
    // board diamonds clip the field; no tile-local envelope cuts the band.
    vec2 projected = (map_origin + local_position) / max(tile_scale, 1.0);
    vec2 p = projected * vec2(1.0, 2.0);
    float radius = length(p);
    float angle = atan(p.y, p.x);
    float rotation = elapsed * 1.55;
    mat2 turn = mat2(vec2(cos(rotation), -sin(rotation)), vec2(sin(rotation), cos(rotation)));
    vec2 flow = turn * p;
    float broad = turbulence(flow * 2.6 + seed);
    float fine = turbulence(flow * 7.5 + seed * 1.7);
    float ring_radius = 0.18 + spread * (0.22 + max_ring * 0.50);
    float twist = sin(angle * 5.0 - elapsed * 7.8 + radius * 4.0) * 0.045;
    float band_axis = radius - ring_radius + (broad - 0.5) * 0.10 + twist;
    float advance = released ? smoothstep(0.0, 0.16, spread) : 0.0;
    float band_body = exp(-band_axis * band_axis * 22.0) * advance;
    float band_turbulence = smoothstep(0.25, 0.76, broad * 0.58 + fine * 0.42) * band_body;
    float white_core = exp(-band_axis * band_axis * 165.0)
        * smoothstep(0.56, 0.89, fine) * advance;
    float coverage = released ? smoothstep(0.02, 0.35, spread) : formation * 0.045;
    float mist = smoothstep(0.36, 0.73, broad * 0.62 + fine * 0.38) * coverage;
    float discharge = exp(-contact * 14.0) * step(0.0001, contact);
    float glint = smoothstep(0.92, 0.995, fine) * coverage * (0.22 + discharge * 0.78);
    float visible = 1.0 - dissipation;

    vec3 violet = vec3(0.10, 0.035, 0.42);
    vec3 cyan = mix(vec3(0.06, 0.47, 1.24), tint, 0.28);
    vec3 color = mix(violet, cyan, broad * 0.82);
    vec3 storm_body = mix(vec3(.16, .29, .72), vec3(.45, .76, 1.18), broad);
    color = mix(color, storm_body, band_turbulence * .72);
    color += vec3(0.74, 0.92, 1.34) * (glint + white_core * .68);
    color += vec3(0.10, 0.34, 1.02) * discharge * mist * 0.42;
    float alpha = (mist * 0.15 + band_body * 0.35
        + band_turbulence * 0.46 + white_core * 0.22 + glint * 0.18) * visible;
    COLOR = vec4(color, clamp(alpha, 0.0, 0.88) * COLOR.a);
}
