shader_type canvas_item;
render_mode unshaded;

uniform float ui_start = 0.47;

void fragment() {
    float reading_area = smoothstep(ui_start - 0.14, ui_start + 0.035, UV.x);
    float seam = 1.0 - smoothstep(0.0, 0.012, abs(UV.x - ui_start));
    float vertical_edge = 1.0 - smoothstep(0.0, 0.10, min(UV.y, 1.0 - UV.y));
    vec3 ink = vec3(0.009, 0.015, 0.023);
    vec3 warm_seam = vec3(0.12, 0.078, 0.032);
    vec3 tone = mix(ink, warm_seam, seam * 0.12);
    float alpha = 0.045 + reading_area * 0.61 + vertical_edge * 0.08;
    COLOR = vec4(tone, clamp(alpha, 0.0, 0.78));
}
