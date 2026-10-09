shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float compression : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec2 fault_direction = vec2(1.0, 0.0);
uniform vec3 tint : source_color = vec3(1.0, 0.55, 0.12);
varying vec2 local_position;

void vertex() {
    local_position = VERTEX / max(tile_scale, 1.0);
}

float hash21(vec2 p) {
    p = fract(p * vec2(127.1, 311.7));
    p += dot(p, p.yx + 33.33 + seed * 23.7);
    return fract(p.x * p.y);
}

float noise21(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
        mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0)), f.x), f.y);
}

void fragment() {
    vec2 dir = length(fault_direction) > 0.001 ? normalize(fault_direction) : vec2(1.0, 0.0);
    vec2 tan_dir = vec2(-dir.y, dir.x);
    vec2 p = vec2(dot(local_position, dir), dot(local_position, tan_dir));
    float warp = (noise21(vec2(p.x * 5.5 + seed * 7.0, seed * 13.0)) - 0.5) * 0.17;
    float fissure = 1.0 - smoothstep(0.018, 0.085, abs(p.y + warp));
    float branch_field = abs(fract(p.x * 4.2 + p.y * 6.0 + noise21(p * 9.0) * 0.7) - 0.5);
    float branches = (1.0 - smoothstep(0.025, 0.090, branch_field))
        * smoothstep(0.03, 0.28, abs(p.y)) * (1.0 - smoothstep(0.28, 0.45, abs(p.y)));
    float dark_trench = 1.0 - smoothstep(0.035, 0.17, abs(p.y + warp * 0.75));
    float ground_halo = 1.0 - smoothstep(0.06, 0.34, abs(p.y + warp * 0.55));
    float pulse = 0.78 + sin(elapsed * 7.0 + p.x * 14.0 + seed * 29.0) * 0.22;
    float flash = exp(-contact * 11.0) * step(0.001, contact);
    float formed = smoothstep(0.02, 0.55, compression);
    float fade = 1.0 - smoothstep(0.10, 1.0, dissipation);
    vec3 color = vec3(0.10, 0.035, 0.008) * dark_trench;
    color += tint * ground_halo * (0.16 + flash * 0.14);
    color += tint * (fissure + branches * 0.66) * (0.78 + flash * 0.60);
    color += vec3(1.28, 0.88, 0.26) * fissure * pulse * 0.48;
    float opacity = max(ground_halo * 0.14,
        max(dark_trench * 0.28, (fissure + branches * 0.55) * 0.58));
    COLOR = vec4(color, opacity * formed * fade * COLOR.a);
}
