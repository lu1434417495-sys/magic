shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec2 net_direction = vec2(1.0, 0.0);
uniform vec3 tint : source_color = vec3(0.30, 0.72, 1.0);
varying vec2 local_position;

void vertex() {
    local_position = VERTEX / max(tile_scale, 1.0);
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 345.45));
    p += dot(p, p + 34.345 + seed * 17.1);
    return fract(p.x * p.y);
}

void fragment() {
    vec2 dir = length(net_direction) > 0.001 ? normalize(net_direction) : vec2(1.0, 0.0);
    vec2 tan_dir = vec2(-dir.y, dir.x);
    vec2 p = vec2(dot(local_position, dir), dot(local_position, tan_dir));
    float sway = sin(p.x * 29.0 + elapsed * 11.0 + seed * 19.0) * 0.018;
    float strands = 1.0 - smoothstep(0.018, 0.050,
        abs(fract((p.y + sway) * 9.0 + 0.5) - 0.5));
    float crossbars = 1.0 - smoothstep(0.020, 0.060,
        abs(fract((p.x + sin(p.y * 17.0 + elapsed * 8.0) * 0.012) * 7.0 + 0.5) - 0.5));
    float arc = max(strands * 0.82, crossbars * 0.65);
    float noise = hash21(floor((p + vec2(elapsed * 0.6, 0.0)) * 24.0));
    arc *= mix(0.74, 1.22, noise);
    float pulse = 0.72 + sin(elapsed * 18.0 + p.x * 23.0 + seed * 31.0) * 0.28;
    float break_flash = exp(-contact * 16.0) * step(0.001, contact);
    float formed = smoothstep(0.02, 0.42, formation);
    float fade = 1.0 - smoothstep(0.10, 1.0, dissipation);
    vec3 color = mix(vec3(0.12, 0.28, 0.90), tint * 1.32, strands);
    color += vec3(0.82, 0.34, 1.18) * crossbars * 0.55;
    color += vec3(0.72, 0.94, 1.28) * break_flash;
    COLOR = vec4(color, arc * pulse * formed * fade * (0.31 + break_flash * 0.18) * COLOR.a);
}
