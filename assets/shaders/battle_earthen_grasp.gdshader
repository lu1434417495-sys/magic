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
uniform vec3 tint : source_color = vec3(0.72, 0.50, 0.24);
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
    p = fract(p * vec2(127.1, 311.7));
    p += dot(p, p + 19.19 + seed * 0.023);
    return fract(p.x * p.y);
}

void fragment() {
    vec2 axis = length(direction) > 0.001 ? normalize(direction) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-axis.y, axis.x);
    float path_length = max(distance(origin, endpoint), tile_width * 0.1);
    vec2 path_delta = local_position - origin;
    vec2 q = vec2(dot(path_delta, axis) / path_length - 0.5,
        dot(path_delta, tangent) / max(tile_width, 1.0));
    float jag = (hash21(floor(vec2(q.x * 31.0, seed))) - 0.5) * 0.12;
    float crack = exp(-abs(q.y - jag) * 48.0);
    float front = smoothstep(0.07, -0.05, q.x - (phase_progress * 1.22 - 0.61));
    float branch = exp(-abs(abs(q.y - jag) - abs(sin(q.x * 37.0 + seed) * 0.075)) * 54.0);
    float grit = step(0.79, hash21(floor(local_uv * vec2(37.0, 23.0)) + elapsed * 0.7));
    grit *= smoothstep(0.32, 0.03, abs(q.y)) * front;
    float clasp = smoothstep(1.0, 2.0, phase) * hit * (1.0 - blocked);
    vec2 target_p = (local_position - aim) / max(tile_width, 1.0);
    float palm = exp(-length(target_p * vec2(1.2, 2.7)) * 7.0) * clasp;
    vec2 endpoint_p = (local_position - endpoint) / max(tile_width, 1.0);
    float barrier_dust = blocked * exp(-length(endpoint_p * vec2(1.0, 2.0)) * 7.0);
    vec3 umber = vec3(0.17, 0.075, 0.025);
    vec3 color = mix(umber, tint * 1.14, crack + palm * 0.8);
    color += vec3(1.10, 0.69, 0.26) * (grit * 0.60 + branch * front * 0.16);
    color += vec3(0.70, 0.88, 1.05) * shielded * palm * 0.24;
    float fade = phase > 1.5 ? 1.0 - phase_progress : 1.0;
    float alpha = ((crack + branch * 0.35) * front * 0.62 + grit * 0.42 + palm * 0.58
        + barrier_dust * 0.48) * fade;
    vec2 edge = smoothstep(vec2(0.0), vec2(0.025), local_uv)
        * smoothstep(vec2(0.0), vec2(0.025), vec2(1.0) - local_uv);
    COLOR = vec4(color, min(alpha, 0.88) * edge.x * edge.y * COLOR.a);
}
