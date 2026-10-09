shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec2 origin = vec2(0.0);
uniform vec2 aim = vec2(1.0, 0.0);
uniform vec2 endpoint = vec2(1.0, 0.0);
uniform float tile_width = 96.0;
uniform vec2 direction = vec2(1.0, 0.0);
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(0.35, 0.85, 1.0);
uniform float hit = 0.0;
uniform float critical = 0.0;
uniform float blocked = 0.0;
uniform float shielded = 0.0;
varying vec2 local_uv;
varying vec2 local_position;

void vertex() {
    local_position = VERTEX;
    local_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
}

float hash21(vec2 p) {
    p = fract(p * vec2(219.17, 381.31));
    p += dot(p, p + 23.71 + seed * 0.019);
    return fract(p.x * p.y);
}

void fragment() {
    vec2 axis = length(direction) > 0.001 ? normalize(direction) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-axis.y, axis.x);
    float path_length = max(distance(origin, endpoint), tile_width * 0.1);
    vec2 path_delta = local_position - origin;
    vec2 q = vec2(dot(path_delta, axis) / path_length - 0.5,
        dot(path_delta, tangent) / max(tile_width, 1.0));
    float reveal = smoothstep(0.61, -0.50, q.x - (phase_progress * 1.20 - 0.59));
    float needle = exp(-abs(q.y - sin(q.x * 24.0 + seed) * 0.035) * 46.0) * reveal
        * (1.0 - smoothstep(1.0, 2.0, phase));
    vec2 cage = (local_position - aim) / max(tile_width, 1.0);
    float panel_gate = smoothstep(1.0, 2.0, phase) * hit * (1.0 - blocked);
    float panel_a = smoothstep(0.052, 0.012, abs(cage.x + 0.10 + cage.y * 0.18));
    float panel_b = smoothstep(0.052, 0.012, abs(cage.x - 0.10 - cage.y * 0.16));
    float panel_c = smoothstep(0.052, 0.012, abs(cage.y + 0.02))
        * smoothstep(0.38, 0.20, abs(cage.x));
    float height_mask = smoothstep(0.41, 0.08, abs(cage.y));
    float panels = (panel_a + panel_b + panel_c * 0.72) * height_mask * panel_gate;
    float facet = 0.52 + 0.48 * hash21(floor((cage + 0.5) * vec2(23.0, 31.0)));
    float fracture = step(0.76 - critical * 0.11,
        hash21(floor((cage + 0.5) * vec2(41.0, 37.0)) + floor(phase_progress * 5.0)));
    fracture *= smoothstep(2.0, 3.0, phase) * panels;
    float mist = smoothstep(0.42, 0.04, length(cage * vec2(1.0, 1.5)))
        * smoothstep(2.4, 3.0, phase) * (0.4 + facet * 0.6);
    vec2 endpoint_p = (local_position - endpoint) / max(tile_width, 1.0);
    float barrier_shard = blocked * exp(-length(endpoint_p * vec2(1.0, 2.0)) * 8.0);
    vec3 deep_ice = vec3(0.025, 0.19, 0.38);
    vec3 color = mix(deep_ice, tint * 1.31, panels * 0.62 + needle * 0.41 + facet * 0.15);
    color += vec3(0.77, 1.08, 1.28) * (fracture * 0.72 + mist * 0.25
        + shielded * panels * 0.16);
    float fade = phase > 1.5 ? 1.0 - phase_progress : 1.0;
    float alpha = (needle * 0.48 + panels * (0.45 + facet * 0.19) + fracture * 0.52
        + mist * 0.30 + barrier_shard * 0.46) * fade;
    vec2 edge = smoothstep(vec2(0.0), vec2(0.023), local_uv)
        * smoothstep(vec2(0.0), vec2(0.023), vec2(1.0) - local_uv);
    COLOR = vec4(color, min(alpha, 0.90) * edge.x * edge.y * COLOR.a);
}
