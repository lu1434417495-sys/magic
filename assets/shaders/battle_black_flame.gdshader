shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_width = 96.0;
uniform vec3 tint : source_color = vec3(0.43, 0.08, 0.74);
uniform vec2 local_origin = vec2(0.0);
varying vec2 ghost_position;

void vertex() {
    ghost_position = (VERTEX - local_origin) / max(tile_width, 1.0);
}

float hash_ghost(vec2 p) {
    p = fract(p * vec2(141.17, 287.41));
    p += dot(p, p + 43.29 + seed * 0.021);
    return fract(p.x * p.y);
}

float noise_ghost(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_ghost(i), hash_ghost(i + vec2(1.0, 0.0)), f.x),
        mix(hash_ghost(i + vec2(0.0, 1.0)), hash_ghost(i + vec2(1.0)), f.x), f.y);
}

void fragment() {
    vec4 source = COLOR;
    vec2 rising = ghost_position * vec2(4.6, 3.1)
        + vec2(elapsed * 0.27, -elapsed * 0.74);
    float broad = noise_ghost(rising);
    float folds = noise_ghost(rising * 2.07 + vec2(8.4, -3.1));
    float wisps = noise_ghost(rising * 4.23 + vec2(-2.7, 12.6));
    float smoke = broad * 0.50 + folds * 0.33 + wisps * 0.17;
    float curl = 0.5 + 0.5 * sin(ghost_position.x * 10.8 - ghost_position.y * 4.6
        + elapsed * 5.2 + broad * 4.1);
    float torn_edge = smoothstep(0.18, 0.83, smoke + curl * 0.22);
    float absorption = step(1.5, phase) * (1.0 - step(2.5, phase))
        * smoothstep(0.0, 0.42, phase_progress) * (1.0 - phase_progress);
    vec3 void_color = vec3(0.018, 0.006, 0.032);
    vec3 ghost_violet = max(tint, vec3(0.38, 0.055, 0.63));
    vec3 color = mix(void_color, source.rgb * ghost_violet * 1.34,
        0.24 + torn_edge * 0.55);
    color += vec3(0.58, 0.17, 0.96) * folds * (0.15 + absorption * 0.34);
    float veil = (0.48 + smoke * 0.40 + torn_edge * 0.12)
        * (1.0 - absorption * 0.16);
    COLOR = vec4(color, source.a * veil);
}
