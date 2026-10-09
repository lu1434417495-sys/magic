shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_width = 96.0;
uniform vec3 tint : source_color = vec3(1.0, 0.86, 0.18);
varying vec2 conductor_position;

void vertex() {
    conductor_position = VERTEX / max(tile_width, 1.0);
}

float hash_conductor(vec2 p) {
    p = fract(p * vec2(137.13, 301.97));
    p += dot(p, p.yx + 33.71 + seed * 0.023);
    return fract(p.x * p.y);
}

void fragment() {
    vec4 source = COLOR;
    float cell = hash_conductor(floor(conductor_position * 31.0));
    float pulse = 0.64 + 0.36 * sin(elapsed * 31.0 + cell * 12.0);
    float stitch = step(1.5, phase) * (1.0 - step(2.5, phase))
        * smoothstep(0.0, 0.26, phase_progress);
    float polarity = step(0.5, fract(conductor_position.x * 5.0
        + conductor_position.y * 7.0 + seed * 0.013));
    vec3 yellow = max(tint, vec3(1.0, 0.82, 0.13));
    vec3 violet = vec3(0.66, 0.20, 1.18);
    vec3 electric = mix(violet, yellow, polarity);
    vec3 core = vec3(1.52, 1.55, 1.18);
    vec3 color = source.rgb * mix(electric, core, pulse * (0.42 + stitch * 0.24));
    color += electric * cell * stitch * (1.0 - phase_progress) * 0.20;
    COLOR = vec4(color, source.a * (0.91 + pulse * 0.09));
}
