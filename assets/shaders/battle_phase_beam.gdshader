shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float travel : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float band_index = 0.0;
uniform float band_count = 1.0;
uniform vec3 tint : source_color = vec3(.72, .44, 1.0);

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32 + seed * .017);
    return fract(p.x * p.y);
}

void fragment() {
    vec2 p = UV;
    float coherent = smoothstep(0.0, .32, travel);
    float line_distance = abs(p.y - .5);
    float carrier_edge = smoothstep(0.0, .08, p.x) * smoothstep(0.0, .08, 1.0 - p.x);
    float phase_noise = hash21(floor(vec2(p.x * 34.0 + elapsed * 13.0,
        band_index + seed * .03)));
    float pulse = .84 + sin(p.x * 27.0 - elapsed * 24.0 + seed) * .12;
    float core = 1.0 - smoothstep(.015, .068, line_distance);
    float coherent_haze = 1.0 - smoothstep(.055, .24, line_distance);
    float ghost_a = 1.0 - smoothstep(.018, .045,
        abs(p.y - .5 - .082 - sin(p.x * 18.0 + elapsed * 8.0) * .012));
    float ghost_b = 1.0 - smoothstep(.018, .045,
        abs(p.y - .5 + .076 - sin(p.x * 15.0 - elapsed * 7.0) * .014));
    float breakup = smoothstep(.14, .92, contact);
    float slices = step(.38 + breakup * .36, phase_noise);
    float split = breakup * (.48 + phase_noise * .52);
    vec3 violet = mix(vec3(.24, .035, .58), tint, .56);
    vec3 cyan = vec3(.28, 1.02, 1.24);
    vec3 rose = vec3(1.10, .38, 1.19);
    vec3 color = violet * (core * .82 + coherent_haze * .32 + ghost_a * .42 + ghost_b * .35);
    color += cyan * ghost_a * (.48 + split * .42);
    color += rose * ghost_b * (.44 + split * .46);
    color += vec3(1.28, 1.22, 1.36) * core * pulse;
    color += mix(cyan, rose, phase_noise) * slices * split * .58;
    float alpha = (core * .96 + coherent_haze * .30 + ghost_a * .43 + ghost_b * .40)
        * coherent * carrier_edge * (1.0 - dissipation);
    alpha *= 1.0 - slices * split * .64;
    alpha *= 1.0 - breakup * .24;
    COLOR = vec4(color, alpha * COLOR.a);
}
