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
uniform vec3 tint : source_color = vec3(0.35, 0.86, 1.0);
uniform float hit = 0.0;
uniform float blocked = 0.0;
uniform float shielded = 0.0;
varying vec2 local_uv;
varying vec2 local_position;

void vertex() {
    local_position = VERTEX;
    local_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 345.45));
    p += dot(p, p + 34.345 + seed * 0.017);
    return fract(p.x * p.y);
}

void fragment() {
    vec2 axis = length(direction) > 0.001 ? normalize(direction) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-axis.y, axis.x);
    float path_length = max(distance(origin, endpoint), tile_width * 0.1);
    vec2 path_delta = local_position - origin;
    vec2 q = vec2(dot(path_delta, axis) / path_length - 0.5,
        dot(path_delta, tangent) / max(tile_width, 1.0));
    float reach = smoothstep(0.64, -0.48, q.x - (phase_progress * 1.25 - 0.58));
    float braid_a = exp(-abs(q.y - sin(q.x * 24.0 + elapsed * 8.0) * 0.055) * 38.0);
    float braid_b = exp(-abs(q.y + sin(q.x * 21.0 - elapsed * 7.0) * 0.052) * 38.0);
    vec2 frost_grid = local_uv * vec2(42.0, 18.0);
    vec2 frost_cell = fract(frost_grid) - vec2(0.5);
    float frost_shape = smoothstep(0.20, 0.055, abs(frost_cell.x) + abs(frost_cell.y));
    float frost = step(0.86, hash21(floor(frost_grid))) * frost_shape
        * smoothstep(0.34, 0.03, abs(q.y));
    vec2 target_p = (local_position - aim) / max(tile_width, 1.0);
    float clamp = smoothstep(0.045, 0.012, abs(length(target_p * vec2(0.72, 1.0)) - 0.23));
    clamp *= smoothstep(1.0, 2.0, phase) * hit * (1.0 - blocked);
    vec2 endpoint_p = (local_position - endpoint) / max(tile_width, 1.0);
    float barrier_scatter = blocked * exp(-length(endpoint_p * vec2(1.0, 1.7)) * 8.0);
    float glow = (braid_a + braid_b) * reach;
    vec3 color = mix(vec3(0.02, 0.16, 0.30), tint * 1.28, clamp + glow * 0.62);
    color += vec3(0.65, 0.94, 1.20) * (frost * 0.58 + shielded * glow * 0.22
        + barrier_scatter * 0.55);
    float fade = phase > 1.5 ? 1.0 - phase_progress : 1.0;
    float alpha = (glow * 0.58 + frost * 0.22 + clamp * 0.62 + barrier_scatter * 0.45) * fade;
    vec2 edge = smoothstep(vec2(0.0), vec2(0.025), local_uv)
        * smoothstep(vec2(0.0), vec2(0.025), vec2(1.0) - local_uv);
    COLOR = vec4(color, min(alpha, 0.86) * edge.x * edge.y * COLOR.a);
}
