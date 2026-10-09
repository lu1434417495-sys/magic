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
uniform vec3 tint : source_color = vec3(0.40, 0.76, 1.0);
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
    p = fract(p * vec2(234.34, 435.35));
    p += dot(p, p + 27.17 + seed * 0.013);
    return fract(p.x * p.y);
}

void fragment() {
    vec2 axis = length(direction) > 0.001 ? normalize(direction) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-axis.y, axis.x);
    float path_length = max(distance(origin, endpoint), tile_width * 0.1);
    vec2 path_delta = local_position - origin;
    vec2 q = vec2(dot(path_delta, axis) / path_length - 0.5,
        dot(path_delta, tangent) / max(tile_width, 1.0));
    float reveal = smoothstep(0.63, -0.49, q.x - (phase_progress * 1.24 - 0.59));
    float braid_a = exp(-abs(q.y - sin(q.x * 30.0 - elapsed * 9.0) * 0.045) * 44.0);
    float braid_b = exp(-abs(q.y + sin(q.x * 27.0 - elapsed * 8.0 + 2.1) * 0.05) * 42.0);
    vec2 target_p = (local_position - aim) / max(tile_width, 1.0);
    float knot = exp(-length(target_p * vec2(1.0, 1.8)) * 13.0);
    knot *= smoothstep(1.0, 2.0, phase) * hit * (1.0 - blocked);
    float ripples = exp(-abs(length(target_p * vec2(1.0, 1.4))
        - (0.06 + 0.22 * fract(elapsed * 1.7))) * 43.0) * hit * (1.0 - blocked);
    float mote = step(0.91, hash21(floor(local_uv * vec2(47.0, 21.0))
        + vec2(-elapsed * 3.0, elapsed)));
    mote *= smoothstep(0.33, 0.02, abs(q.y));
    vec2 endpoint_p = (local_position - endpoint) / max(tile_width, 1.0);
    float barrier_fold = blocked * exp(-length(endpoint_p * vec2(1.0, 2.3)) * 9.0);
    vec3 violet = vec3(0.42, 0.18, 1.08);
    vec3 color = mix(violet, tint * 1.25, braid_a * 0.45 + braid_b * 0.45 + knot);
    color += vec3(0.76, 0.96, 1.25) * (ripples * 0.48 + mote * 0.54
        + shielded * knot * 0.24);
    float fade = phase > 1.5 ? 1.0 - phase_progress : 1.0;
    float alpha = ((braid_a + braid_b) * reveal * 0.42 + knot * 0.60 + ripples * 0.34
        + mote * reveal * 0.28 + barrier_fold * 0.44) * fade;
    vec2 edge = smoothstep(vec2(0.0), vec2(0.022), local_uv)
        * smoothstep(vec2(0.0), vec2(0.022), vec2(1.0) - local_uv);
    COLOR = vec4(color, min(alpha, 0.82) * edge.x * edge.y * COLOR.a);
}
