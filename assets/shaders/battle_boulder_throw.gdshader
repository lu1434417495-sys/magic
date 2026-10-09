shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_width = 96.0;
uniform vec3 tint : source_color = vec3(0.52, 0.40, 0.25);
uniform vec2 local_origin = vec2(0.0);
varying vec2 rock_position;

void vertex() {
    // The player updates local_origin from the finite phase clock so mineral
    // grain remains attached to the spinning carrier instead of the map.
    rock_position = (VERTEX - local_origin) / max(tile_width, 1.0);
}

float hash_rock(vec2 p) {
    p = fract(p * vec2(113.53, 349.27));
    p += dot(p, p.yx + 27.17 + seed * 0.017);
    return fract(p.x * p.y);
}

void fragment() {
    vec4 source = COLOR;
    vec2 strata_cell = floor(vec2(rock_position.x * 13.0 + rock_position.y * 5.0,
        rock_position.y * 17.0 - rock_position.x * 3.0));
    float grain = hash_rock(strata_cell);
    float coarse = hash_rock(floor(rock_position * 5.2) + vec2(7.0, 19.0));
    float mineral = 1.0 - smoothstep(0.035, 0.105,
        abs(fract(rock_position.x * 3.9 - rock_position.y * 5.7 + grain * 0.31) - 0.5));
    float impact_dust = step(1.5, phase) * (1.0 - step(2.5, phase))
        * smoothstep(0.0, 0.35, phase_progress) * (1.0 - phase_progress);
    float roughness = 0.78 + grain * 0.19 + coarse * 0.12;
    vec3 warm_mineral = max(tint, vec3(0.40, 0.31, 0.19));
    vec3 color = source.rgb * roughness;
    color = mix(color, color * warm_mineral * 1.42, coarse * 0.16);
    color += warm_mineral * mineral * (0.045 + impact_dust * 0.055);
    COLOR = vec4(color, source.a * (0.94 + grain * 0.06));
}
