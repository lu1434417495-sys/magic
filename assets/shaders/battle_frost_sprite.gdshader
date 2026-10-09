shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform float prominence : hint_range(0.0, 1.0) = 0.0;
uniform vec3 tint : source_color = vec3(0.40, 0.90, 1.0);

varying vec2 local_position;

void vertex() {
    local_position = VERTEX / max(1.0, tile_scale);
}

float frost_hash(vec2 p) {
    p = fract(p * vec2(127.1, 311.7));
    p += dot(p, p + 29.31 + seed * 43.0);
    return fract(p.x * p.y);
}

float frost_noise(vec2 p) {
    vec2 cell = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(frost_hash(cell), frost_hash(cell + vec2(1.0, 0.0)), f.x),
        mix(frost_hash(cell + vec2(0.0, 1.0)), frost_hash(cell + vec2(1.0)), f.x), f.y);
}

float frost_fbm(vec2 p) {
    float value = frost_noise(p) * 0.57;
    value += frost_noise(p * 2.13 + vec2(4.1, -7.3)) * 0.27;
    value += frost_noise(p * 4.31 + vec2(-6.5, 3.9)) * 0.16;
    return value;
}

float soft_ellipse(vec2 p, vec2 center, vec2 radius, float softness) {
    float d = length((p - center) / max(radius, vec2(0.001)));
    return 1.0 - smoothstep(1.0 - softness, 1.0 + softness, d);
}

vec2 rotate_point(vec2 p, float angle) {
    float c = cos(angle);
    float s = sin(angle);
    return vec2(c * p.x - s * p.y, s * p.x + c * p.y);
}

void fragment() {
    vec2 p = local_position;
    float appear = smoothstep(0.015, 0.42, formation);
    float fade = 1.0 - smoothstep(0.24, 1.0, dissipation);
    float close = smoothstep(0.0, 0.28, contact);
    float spiral = formation * 5.4035394
        + elapsed * (2.55 + seed * 0.88) + seed * 6.2831853;
    vec2 body = vec2((cos(spiral) * 0.13 + sin(spiral * 0.61) * 0.026)
            * (1.0 - close),
        -0.37 - 0.070 * sin(spiral * 1.18) + 0.20 * close);
    vec2 q = p - body;
    float local_noise = frost_fbm(q * vec2(11.0, 9.0)
        + vec2(elapsed * 0.18, -elapsed * 0.26) + seed * 9.0);
    float wing_open = (1.0 - close)
        * (0.76 + 0.22 * sin(elapsed * (8.6 + seed * 2.2) + seed * 17.0));
    wing_open = max(0.055, wing_open);
    float spin = sin(spiral * 0.47 + seed * 5.0) * 0.18 * (1.0 - close);
    vec2 wing_q = rotate_point(q, spin);

    float wing_cyan = 0.0;
    float wing_blue = 0.0;
    float feather_silk = 0.0;
    float wing_haze = 0.0;
    for (int i = 0; i < 2; i++) {
        float side = float(i) * 2.0 - 1.0;
        float flutter = sin(elapsed * (8.9 + float(i) * 0.73) + seed * 21.0
            + float(i) * 1.17) * 0.10;
        float side_open = max(0.045, wing_open * (0.92 + side * flutter));
        float span = 0.070 + side_open * (0.205 + prominence * 0.035);
        float x = side * wing_q.x;
        float u = clamp((x - 0.020) / span, 0.0, 1.0);
        float inside_span = smoothstep(0.010, 0.030, x)
            * (1.0 - smoothstep(span - 0.018, span + 0.008, x));
        float sweep = sin(u * 3.14159265);
        float center_y = -0.018 - sweep * (0.070 + side_open * 0.038)
            + u * (0.060 + side * flutter * 0.045);
        float half_width = (0.006 + pow(max(sweep, 0.0), 0.66)
            * (0.050 + side_open * 0.026)) * (0.88 + prominence * 0.12);
        float signed_edge = abs(wing_q.y - center_y);
        float membrane = (1.0 - smoothstep(half_width * 0.72, half_width, signed_edge))
            * inside_span;
        float rim = (1.0 - smoothstep(0.004, 0.013,
            abs(signed_edge - half_width * 0.84))) * inside_span;
        float vein_phase = u * 3.4 + (wing_q.y - center_y)
            / max(half_width, 0.008) * 0.72 + local_noise * 0.16;
        float silk = (1.0 - smoothstep(0.035, 0.14, abs(sin(vein_phase * 3.14159265))))
            * membrane;
        if (i == 0) {
            wing_cyan += rim * 0.92 + membrane * 0.44;
        } else {
            wing_blue += rim * 0.86 + membrane * 0.42;
        }
        feather_silk += silk * (0.42 + prominence * 0.26);
        wing_haze += membrane * local_noise * 0.24;
    }

    float torso = soft_ellipse(q, vec2(0.0, 0.012), vec2(0.038, 0.071), 0.28);
    float head = soft_ellipse(q, vec2(0.0, -0.061), vec2(0.030, 0.036), 0.30);
    float core = soft_ellipse(q, vec2(0.0, -0.008), vec2(0.019, 0.037), 0.34);
    float crown = 1.0 - smoothstep(0.014, 0.046,
        abs(length((q - vec2(0.0, -0.076)) * vec2(1.0, 1.34)) - 0.047));
    crown *= 0.52 + local_noise * 0.48;
    float transmitted = exp(-length(q * vec2(1.12, 0.88)) * 16.0)
        * (0.76 + 0.14 * sin(elapsed * 7.4 + seed * 11.0));

    vec2 dust_grid = q * 17.0 + vec2(elapsed * 0.19, elapsed * 0.42);
    vec2 dust_cell = floor(dust_grid);
    vec2 dust_point = fract(dust_grid) - vec2(0.5);
    float dust_seed = frost_hash(dust_cell + vec2(seed * 13.0, 8.7));
    float ice_dust = smoothstep(0.87, 0.985, dust_seed)
        * (1.0 - smoothstep(0.035, 0.14, length(dust_point)))
        * smoothstep(0.08, 0.18, length(q))
        * (1.0 - smoothstep(0.22, 0.47, length(q))) * (1.0 - close * 0.32);
    float dust_stream = exp(-abs(q.x + sin(q.y * 17.0 + elapsed * 1.6) * 0.020) * 24.0)
        * smoothstep(0.035, 0.12, q.y) * (1.0 - smoothstep(0.26, 0.50, q.y))
        * (0.34 + frost_fbm(q * 14.0 + vec2(seed * 7.0, elapsed * 0.33)) * 0.66);

    float flash = sin(clamp(contact / 0.26, 0.0, 1.0) * 3.14159265);
    float contact_wave = (1.0 - smoothstep(0.018, 0.058,
        abs(length(p * vec2(1.0, 1.50)) - (0.06 + contact * 0.32)))) * flash;
    float cold_flash = exp(-length(p * vec2(1.0, 1.28)) * 11.0) * flash;

    vec2 ground_q = vec2(p.x, (p.y - 0.055) * 3.2);
    float ground_noise = frost_fbm(ground_q * 14.0
        + vec2(elapsed * 0.09, -elapsed * 0.12));
    float ground_reflection = (1.0 - smoothstep(0.06, 0.43 + ground_noise * 0.05,
        length(ground_q))) * (0.20 + flash * 0.42);

    vec3 palette_tint = clamp(tint, vec3(0.64, 0.78, 0.86), vec3(1.22));
    vec3 deep_frost = vec3(0.045, 0.22, 0.38) * palette_tint;
    vec3 ice_blue = vec3(0.25, 0.76, 1.20) * palette_tint;
    vec3 ice_cyan = vec3(0.46, 1.16, 1.38) * palette_tint;
    vec3 pearl = vec3(1.08, 1.36, 1.52) * palette_tint;
    float dark_weight = wing_haze + ground_reflection * 0.24;
    float blue_weight = wing_blue * 0.74 + torso * 0.46 + ice_dust * 0.38;
    float cyan_weight = wing_cyan * 0.74 + feather_silk * 0.62
        + head * 0.56 + crown * 0.44 + contact_wave * 0.58;
    float light_weight = core + transmitted * 0.64 + cold_flash * 0.58
        + ice_dust * 0.44 + dust_stream * 0.32 + ground_reflection * 0.18;
    vec3 color = (deep_frost * dark_weight + ice_blue * blue_weight
        + ice_cyan * cyan_weight + pearl * light_weight)
        / max(dark_weight + blue_weight + cyan_weight + light_weight, 0.001);
    float alpha = wing_cyan * 0.45 + wing_blue * 0.43 + wing_haze * 0.18
        + feather_silk * 0.38 + torso * 0.50 + head * 0.48 + core * 0.62
        + crown * 0.32 + transmitted * 0.22 + ice_dust * 0.48 + dust_stream * 0.24
        + contact_wave * 0.44 + cold_flash * 0.20 + ground_reflection * 0.13;
    vec2 edge = smoothstep(vec2(0.0), vec2(0.045), UV)
        * smoothstep(vec2(0.0), vec2(0.045), vec2(1.0) - UV);
    float role_alpha = mix(0.72, 1.0, prominence);
    COLOR = vec4(color, min(alpha * appear * fade * role_alpha, 0.90)
        * edge.x * edge.y * COLOR.a);
}
