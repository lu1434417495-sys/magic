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
uniform vec3 tint : source_color = vec3(0.78, 0.35, 0.82);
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
    p = fract(p * vec2(173.13, 317.17));
    p += dot(p, p + 31.41 + seed * 0.029);
    return fract(p.x * p.y);
}

void fragment() {
    vec2 axis = length(direction) > 0.001 ? normalize(direction) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-axis.y, axis.x);
    float path_length = max(distance(origin, endpoint), tile_width * 0.1);
    vec2 path_delta = local_position - origin;
    vec2 q = vec2(dot(path_delta, axis) / path_length - 0.5,
        dot(path_delta, tangent) / max(tile_width, 1.0));
    float reveal = smoothstep(0.62, -0.50, q.x - (phase_progress * 1.22 - 0.60));
    float packet_coord = (q.x + 0.5) * 5.4 - elapsed * 1.35;
    float packet = 1.0 - smoothstep(0.10, 0.42, abs(fract(packet_coord) - 0.5));
    float flight_only = 1.0 - smoothstep(1.0, 2.0, phase);
    float whisper_a = exp(-abs(q.y - sin(q.x * 16.0 - elapsed * 4.7) * 0.09) * 28.0)
        * packet * flight_only;
    float whisper_b = exp(-abs(q.y + sin(q.x * 19.0 - elapsed * 5.4 + 1.7) * 0.07) * 31.0)
        * packet * flight_only;
    vec2 head_center = aim - vec2(0.0, tile_width * 0.12);
    vec2 head = (local_position - head_center) / max(tile_width, 1.0) * vec2(1.0, 1.38);
    float orbit = exp(-abs(length(head) - (0.12 + 0.018 * sin(elapsed * 5.0))) * 37.0);
    orbit *= smoothstep(1.0, 2.0, phase) * hit * (1.0 - blocked);
    vec2 mouth_p = head - vec2(cos(elapsed * 2.7), sin(elapsed * 2.7)) * 0.095;
    float mouth = exp(-abs(length(mouth_p * vec2(1.0, 2.4)) - 0.032) * 86.0)
        * hit * (1.0 - blocked);
    float mist = smoothstep(0.58, 0.06, length(head))
        * (0.35 + 0.65 * hash21(floor(local_uv * vec2(31.0, 27.0)) + elapsed * 0.4));
    mist *= smoothstep(1.0, 2.0, phase) * hit * (1.0 - blocked);
    vec2 endpoint_p = (local_position - endpoint) / max(tile_width, 1.0);
    float barrier_echo = blocked * exp(-length(endpoint_p * vec2(1.0, 1.8)) * 7.0);
    vec3 plum = vec3(0.28, 0.055, 0.42);
    vec3 color = mix(plum, tint * 1.30, whisper_a * 0.42 + whisper_b * 0.38 + orbit);
    color += vec3(1.16, 0.58, 1.14) * (mouth * 0.62 + mist * 0.17
        + shielded * orbit * 0.19);
    float fade = phase > 1.5 ? 1.0 - phase_progress : 1.0;
    float alpha = ((whisper_a + whisper_b) * reveal * 0.31 + orbit * 0.47 + mouth * 0.72
        + mist * 0.24 + barrier_echo * 0.42) * fade;
    vec2 edge = smoothstep(vec2(0.0), vec2(0.026), local_uv)
        * smoothstep(vec2(0.0), vec2(0.026), vec2(1.0) - local_uv);
    COLOR = vec4(color, min(alpha, 0.76) * edge.x * edge.y * COLOR.a);
}
