shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_width = 96.0;
uniform vec3 tint : source_color = vec3(1.0, 0.25, 0.035);
varying vec2 ember_position;

void vertex() {
    ember_position = VERTEX / max(tile_width, 1.0);
}

float hash_ember(vec2 p) {
    p = fract(p * vec2(123.37, 317.91));
    p += dot(p, p.yx + 31.73 + seed * 0.013);
    return fract(p.x * p.y);
}

void fragment() {
    vec4 source = COLOR;
    vec2 cell = floor(ember_position * 18.0);
    float grain = hash_ember(cell);
    float crack_flicker = 0.72 + 0.28 * sin(elapsed * 17.0 + grain * 6.283);
    float closing_flash = smoothstep(0.70, 0.98, phase_progress)
        * (1.0 - smoothstep(0.98, 1.0, phase_progress));
    float impact = step(1.5, phase) * (1.0 - step(2.5, phase));
    float ember = smoothstep(0.42, 0.92, grain) * crack_flicker;
    vec3 coal = source.rgb * vec3(0.68, 0.49, 0.42);
    vec3 hot = mix(max(tint, vec3(0.88, 0.16, 0.018)), vec3(1.75, 0.72, 0.10),
        ember * 0.72 + closing_flash * 0.28);
    vec3 color = mix(coal, hot, clamp(0.20 + ember * 0.34 + impact * closing_flash * 0.46, 0.0, 1.0));
    color += hot * impact * ember * 0.18;
    COLOR = vec4(color, source.a * (0.90 + ember * 0.10));
}
