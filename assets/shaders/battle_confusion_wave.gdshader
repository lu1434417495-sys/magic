shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float travel : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec2 map_origin = vec2(0.0);
uniform vec2 flow_direction = vec2(1.0, 0.0);
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(0.92, 0.22, 0.82);
varying vec2 local_uv;
varying vec2 map_position;

void vertex() {
    local_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    map_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32 + seed * 0.013);
    return fract(p.x * p.y);
}

float ribbon(vec2 p, float lane, float phase, float thickness) {
    float wave = sin(p.x * 7.0 + phase + sin(p.x * 2.3 - elapsed) * 0.8) * 0.12;
    return exp(-abs(p.y - lane - wave) / thickness);
}

void fragment() {
    vec2 direction = length(flow_direction) > 0.001 ? normalize(flow_direction) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    vec2 world = vec2(dot(map_position, direction), dot(map_position, tangent));
    vec2 p = (local_uv - vec2(0.5, 0.62)) * vec2(3.0, 2.1);
    p.x += world.x * 0.16 - elapsed * 0.55;
    float r0 = ribbon(p, -0.28, seed * 0.07, 0.055);
    float r1 = ribbon(p, 0.02, seed * 0.11 + 2.1, 0.047);
    float r2 = ribbon(p, 0.29, seed * 0.17 + 4.2, 0.060);
    float distortion = sin((p.x + p.y) * 13.0 + elapsed * 8.0 + seed) * 0.5 + 0.5;
    float front = smoothstep(-0.45, 0.7, travel - local_uv.x * 0.36);
    float flare = exp(-length(p * vec2(0.45, 1.0)) * 1.6) * contact;
    float mirage_body = exp(-abs(p.y + sin(p.x * 2.4 - elapsed * 2.0) * 0.13) * 1.65)
        * smoothstep(-1.35, -0.42, p.x) * smoothstep(1.38, 0.46, p.x);
    vec3 magenta = mix(vec3(0.34, 0.025, 0.48), vec3(1.18, 0.10, 0.72), distortion);
    vec3 violet = mix(vec3(0.20, 0.04, 0.52), tint * 1.20, 0.55 + 0.35 * distortion);
    vec3 color = magenta * r0 + violet * r1 + mix(violet, vec3(1.25, 0.62, 1.10), 0.45) * r2;
    color += mix(vec3(0.42, 0.035, 0.62), vec3(1.12, 0.16, 0.76), distortion)
        * mirage_body * 0.72;
    color += vec3(1.25, 0.40, 1.05) * flare * 0.45;
    float grain = step(0.92, hash21(floor((world + p) * 18.0 + elapsed * 2.0)));
    color += vec3(1.2, 0.55, 1.1) * grain * (r0 + r1 + r2) * 0.25;
    vec2 edge = smoothstep(vec2(0.0), vec2(0.08), local_uv)
        * smoothstep(vec2(0.0), vec2(0.08), vec2(1.0) - local_uv);
    float alpha = clamp((r0 + r1 + r2) * 0.54 + mirage_body * 0.22
        + flare * 0.20 + grain * 0.07, 0.0, 0.72);
    alpha *= edge.x * edge.y * front * smoothstep(0.0, 0.30, formation + travel)
        * (1.0 - smoothstep(0.16, 1.0, dissipation));
    COLOR = vec4(color, alpha * COLOR.a);
}
