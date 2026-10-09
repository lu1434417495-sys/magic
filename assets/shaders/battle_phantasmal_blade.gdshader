shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float flight_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec2 origin = vec2(0.0);
uniform vec2 endpoint = vec2(1.0, 0.0);
uniform vec2 source_ground = vec2(0.0);
uniform vec2 endpoint_ground = vec2(1.0, 0.0);
uniform vec2 direction = vec2(1.0, 0.0);
uniform float tile_width = 96.0;
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(1.0);
uniform float released = 0.0;
uniform float critical = 0.0;
uniform float blocked = 0.0;
uniform float shielded = 0.0;

varying vec2 world_position;
varying vec2 carrier_uv;

void vertex() {
    world_position = VERTEX;
    carrier_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
}

float phantom_hash(vec2 p) {
    p = fract(p * vec2(167.37, 293.71));
    p += dot(p, p.yx + 27.13 + seed * 0.019);
    return fract(p.x * p.y);
}

float phantom_noise(vec2 p) {
    vec2 cell = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(phantom_hash(cell), phantom_hash(cell + vec2(1.0, 0.0)), f.x),
        mix(phantom_hash(cell + vec2(0.0, 1.0)), phantom_hash(cell + vec2(1.0)), f.x), f.y);
}

float phantom_fbm(vec2 p) {
    float sum = phantom_noise(p) * 0.57;
    sum += phantom_noise(p * 2.07 + vec2(5.3, -7.1)) * 0.27;
    sum += phantom_noise(p * 4.19 + vec2(-4.7, 9.2)) * 0.16;
    return sum;
}

float blade_domain(float x) {
    return smoothstep(-0.47, -0.42, x)
        * (1.0 - smoothstep(0.42, 0.47, x));
}

float blade_curve(float x, float blade_side) {
    float u = clamp((x + 0.47) / 0.94, 0.0, 1.0);
    float centered = u * 2.0 - 1.0;
    float arch = max(0.0, 1.0 - centered * centered);
    return blade_side * (-0.050 + arch * 0.185);
}

float blade_half_width(float x) {
    float u = clamp((x + 0.47) / 0.94, 0.0, 1.0);
    float taper = max(0.0, sin(u * 3.14159265));
    return pow(taper, 0.88) * 0.082 * mix(1.10, 0.72, u);
}

float blade_body(vec2 position, vec2 center, vec2 blade_direction,
    float blade_side, float width) {
    vec2 blade_tangent = vec2(-blade_direction.y, blade_direction.x);
    vec2 q = (position - center) / width;
    float x = dot(q, blade_direction);
    float y = dot(q, blade_tangent);
    float half_width = blade_half_width(x);
    float curve = blade_curve(x, blade_side);
    float signed_distance = abs(y - curve) - half_width;
    return (1.0 - smoothstep(-0.010, 0.016, signed_distance)) * blade_domain(x);
}

float blade_dark_face(vec2 position, vec2 center, vec2 blade_direction,
    float blade_side, float width) {
    vec2 blade_tangent = vec2(-blade_direction.y, blade_direction.x);
    vec2 q = (position - center) / width;
    float x = dot(q, blade_direction);
    float y = dot(q, blade_tangent);
    float half_width = blade_half_width(x);
    float face_width = max(half_width, 0.002);
    float curve = blade_curve(x, blade_side);
    float signed_face = (y - curve) * blade_side;
    float inside = 1.0 - smoothstep(-0.008, 0.014,
        abs(y - curve) - half_width * 0.94);
    return (1.0 - smoothstep(-face_width * 0.20, face_width * 0.62, signed_face))
        * inside * blade_domain(x);
}

float blade_bright_edge(vec2 position, vec2 center, vec2 blade_direction,
    float blade_side, float width) {
    vec2 blade_tangent = vec2(-blade_direction.y, blade_direction.x);
    vec2 q = (position - center) / width;
    float x = dot(q, blade_direction);
    float y = dot(q, blade_tangent);
    float half_width = blade_half_width(x);
    float curve = blade_curve(x, blade_side);
    float edge_position = curve + blade_side * half_width * 0.72;
    return exp(-abs(y - edge_position) / max(half_width * 0.11, 0.0035))
        * blade_domain(x);
}

float blade_outline(vec2 position, vec2 center, vec2 blade_direction,
    float blade_side, float width) {
    vec2 blade_tangent = vec2(-blade_direction.y, blade_direction.x);
    vec2 q = (position - center) / width;
    float x = dot(q, blade_direction);
    float y = dot(q, blade_tangent);
    float half_width = blade_half_width(x);
    float curve = blade_curve(x, blade_side);
    float contour_distance = abs(abs(y - curve) - half_width * 0.86);
    return exp(-contour_distance / 0.0075) * blade_domain(x);
}

void fragment() {
    float w = max(tile_width, 1.0);
    vec2 axis = length(direction) > 0.001 ? normalize(direction) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-axis.y, axis.x);
    float p = clamp(phase_progress, 0.0, 1.0);
    float fp = clamp(flight_progress, 0.0, 1.0);
    float charge_gate = 1.0 - step(0.5, phase);
    float flight_gate = step(0.5, phase) * (1.0 - step(1.5, phase));
    float impact_gate = step(1.5, phase) * (1.0 - step(2.5, phase));
    float miss_gate = step(2.5, phase) * (1.0 - step(3.5, phase));
    float fizzle_gate = step(3.5, phase);
    float side = mod(floor(seed), 2.0) < 1.0 ? 1.0 : -1.0;

    vec2 source_q = (world_position - origin) / w;
    float source_radius = length(source_q);
    float source_angle = atan(source_q.y, source_q.x);
    float source_noise = phantom_fbm(source_q * 6.2
        + vec2(elapsed * 0.31, -elapsed * 0.23));
    float command_curve = abs(sin(source_angle * 2.5 - source_radius * 15.0
        + elapsed * 3.2 + source_noise * 2.4));
    float charge_reveal = smoothstep(0.0, 0.28, p) * charge_gate;
    float source_wisps = (1.0 - smoothstep(0.04, 0.22, command_curve))
        * smoothstep(0.08, 0.19, source_radius)
        * (1.0 - smoothstep(0.21, 0.37, source_radius)) * charge_reveal;
    float source_focus = (1.0 - smoothstep(0.025, 0.12, source_radius))
        * charge_reveal * (0.42 + source_noise * 0.58);
    float fizzle_fade = fizzle_gate * (1.0 - p);
    float fizzle_cloud = (1.0 - smoothstep(0.06, 0.30 + p * 0.12, source_radius))
        * (0.36 + source_noise * 0.64) * fizzle_fade;

    float illusion_clock = charge_gate * p * 0.62
        + flight_gate * (0.62 + fp * 0.38);
    float decoy_sway_a = sin(illusion_clock * 3.14159265) * 0.13;
    float decoy_sway_b = sin((illusion_clock * 1.08 + 0.16) * 3.14159265) * 0.11;
    vec2 screen_right = vec2(1.0, 0.0);
    vec2 screen_down = vec2(0.0, 1.0);
    vec2 decoy_center_a = endpoint
        - screen_right * w * (0.46 + decoy_sway_a * 0.26)
        + screen_down * w * (0.28 + decoy_sway_a * 0.12)
        - axis * w * 0.025;
    vec2 decoy_center_b = endpoint
        + screen_right * w * (0.44 + decoy_sway_b * 0.24)
        + screen_down * w * (0.30 - decoy_sway_b * 0.10)
        + axis * w * 0.030;
    vec2 decoy_direction_a = normalize(vec2(0.84, -0.34)
        + tangent * side * 0.14 + screen_down * decoy_sway_a * 0.34);
    vec2 decoy_direction_b = normalize(vec2(-0.76, -0.48)
        - tangent * side * 0.12 - screen_down * decoy_sway_b * 0.30);

    float charge_hint = charge_gate * released * smoothstep(0.14, 0.27, p);
    float decoy_a_flight = flight_gate
        * (1.0 - smoothstep(0.58, 0.82, fp));
    float decoy_b_flight = flight_gate
        * (1.0 - smoothstep(0.68, 0.93, fp));
    float decoy_visibility_a = charge_hint * 0.94 + decoy_a_flight;
    float decoy_visibility_b = charge_hint * 0.90 + decoy_b_flight;
    vec2 decoy_q_a = (world_position - decoy_center_a) / w;
    vec2 decoy_q_b = (world_position - decoy_center_b) / w;
    float decoy_noise_a = phantom_fbm(decoy_q_a * vec2(9.0, 15.0)
        + vec2(elapsed * 0.40, -elapsed * 0.23));
    float decoy_noise_b = phantom_fbm(decoy_q_b * vec2(13.0, 8.0)
        + vec2(-elapsed * 0.31, elapsed * 0.47) + vec2(5.4, -3.1));
    float decoy_break_a = 0.58 + smoothstep(0.30, 0.70, decoy_noise_a) * 0.42;
    float decoy_break_b = 0.54 + smoothstep(0.38, 0.76, decoy_noise_b) * 0.46;
    float decoy_fill_a = blade_body(world_position, decoy_center_a,
        decoy_direction_a, side, w) * decoy_visibility_a
        * (0.22 + decoy_noise_a * 0.20);
    float decoy_fill_b = blade_body(world_position, decoy_center_b,
        decoy_direction_b, -side, w) * decoy_visibility_b
        * (0.20 + decoy_noise_b * 0.18);
    float decoy_outline_a = blade_outline(world_position, decoy_center_a,
        decoy_direction_a, side, w) * decoy_visibility_a * decoy_break_a;
    float decoy_outline_b = blade_outline(world_position, decoy_center_b,
        decoy_direction_b, -side, w) * decoy_visibility_b * decoy_break_b;
    float decoy_silk_a = blade_bright_edge(world_position, decoy_center_a,
        decoy_direction_a, side, w) * decoy_visibility_a
        * smoothstep(0.46, 0.77, decoy_noise_a);
    float decoy_silk_b = blade_bright_edge(world_position, decoy_center_b,
        decoy_direction_b, -side, w) * decoy_visibility_b
        * smoothstep(0.42, 0.74, 1.0 - decoy_noise_b);

    float dissolve_a = flight_gate * smoothstep(0.54, 0.72, fp)
        * (1.0 - smoothstep(0.82, 0.98, fp));
    float dissolve_b = flight_gate * smoothstep(0.64, 0.79, fp)
        * (1.0 - smoothstep(0.88, 1.0, fp));
    float decoy_mist_a = (1.0 - smoothstep(0.05, 0.31, length(decoy_q_a)))
        * (0.24 + decoy_noise_a * 0.54) * dissolve_a;
    float decoy_mist_b = (1.0 - smoothstep(0.05, 0.28, length(decoy_q_b)))
        * (0.22 + decoy_noise_b * 0.50) * dissolve_b;

    float true_reveal = flight_gate * smoothstep(0.70, 0.94, fp);
    vec2 true_armed_center = endpoint - tangent * side * w * 0.23
        - axis * w * 0.055 + vec2(0.0, w * 0.20);
    vec2 true_armed_direction = normalize(axis * 0.86 + tangent * side * 0.42);
    float cut_progress = smoothstep(0.0, 0.44, p);
    float contact_progress = mix(cut_progress, cut_progress * 0.42, blocked);
    vec2 cut_center = endpoint
        - tangent * side * w * mix(0.23, -0.27, contact_progress)
        + axis * w * (-0.055 + sin(contact_progress * 3.14159265) * 0.16)
        + vec2(0.0, w * 0.20);
    vec2 cut_direction = normalize(axis * mix(0.86, 0.38, contact_progress)
        + tangent * side * mix(0.42, -0.92, contact_progress));

    vec2 true_center = true_armed_center;
    vec2 true_direction = true_armed_direction;
    if (impact_gate > 0.5 || miss_gate > 0.5) {
        true_center = cut_center;
        true_direction = cut_direction;
    }
    float contact_gate = impact_gate * (1.0 - smoothstep(0.46, 0.88, p));
    float miss_cut_gate = miss_gate * (1.0 - smoothstep(0.40, 0.92, p));
    float true_outline_gate = true_reveal * 0.74 + contact_gate + miss_cut_gate;
    float true_body_gate = true_reveal * 0.16
        + impact_gate * (1.0 - smoothstep(0.30, 0.68, p))
        + miss_gate * (1.0 - smoothstep(0.24, 0.62, p)) * 0.44;
    float true_body = blade_body(world_position, true_center, true_direction,
        -side, w) * true_body_gate;
    float true_dark_face = blade_dark_face(world_position, true_center,
        true_direction, -side, w) * true_body_gate;
    float true_edge = blade_bright_edge(world_position, true_center,
        true_direction, -side, w) * true_outline_gate;
    float true_outline = blade_outline(world_position, true_center,
        true_direction, -side, w) * true_outline_gate;
    vec2 true_q = (world_position - true_center) / w;
    float true_noise = phantom_fbm(true_q * vec2(8.0, 14.0)
        + vec2(-elapsed * 0.29, elapsed * 0.16));
    true_body *= 0.64 + true_noise * 0.30;

    float after_gate_a = (impact_gate + miss_gate) * smoothstep(0.22, 0.36, p)
        * (1.0 - smoothstep(0.68, 0.94, p));
    float after_gate_b = (impact_gate + miss_gate) * smoothstep(0.30, 0.46, p)
        * (1.0 - smoothstep(0.76, 1.0, p));
    vec2 after_center_a = true_center + tangent * side * w * (0.10 + p * 0.06)
        - axis * w * 0.035;
    vec2 after_center_b = true_center - tangent * side * w * (0.12 + p * 0.05)
        + axis * w * 0.055;
    vec2 after_direction_a = normalize(true_direction + tangent * side * 0.24);
    vec2 after_direction_b = normalize(true_direction - tangent * side * 0.31);
    float after_outline_a = blade_outline(world_position, after_center_a,
        after_direction_a, -side, w) * after_gate_a
        * (0.40 + smoothstep(0.30, 0.72, decoy_noise_a) * 0.60);
    float after_outline_b = blade_outline(world_position, after_center_b,
        after_direction_b, side, w) * after_gate_b
        * (0.34 + smoothstep(0.36, 0.76, decoy_noise_b) * 0.66);

    vec2 contact_q = (world_position - endpoint) / w;
    float contact_x = dot(contact_q, axis);
    float contact_y = dot(contact_q, tangent) * side;
    float sweep_radius = length(vec2(contact_x * 0.92, (contact_y + 0.015) * 0.82));
    float sweep_angle_gate = smoothstep(-0.30, 0.02, contact_x + contact_y * 0.52)
        * (1.0 - smoothstep(0.32, 0.52, contact_x - contact_y * 0.25));
    float sweep_arc = (1.0 - smoothstep(0.018, 0.070,
        abs(sweep_radius - (0.26 + contact_progress * 0.10))))
        * sweep_angle_gate * (impact_gate + miss_gate)
        * (1.0 - smoothstep(0.28, 0.86, p));
    float close_flash = (1.0 - smoothstep(0.025, 0.22, length(contact_q)))
        * sin(clamp(p / 0.30, 0.0, 1.0) * 3.14159265)
        * impact_gate * (1.0 - blocked) * (1.0 - p);

    float recoil_haze = 0.0;
    if (impact_gate > 0.5 || miss_gate > 0.5) {
        vec2 drift = contact_q
            - tangent * side * p * 0.10 + vec2(0.0, p * p * 0.09);
        float smoke = phantom_fbm(drift * 7.4
            + vec2(elapsed * 0.44, -elapsed * 0.29));
        float cloud = 1.0 - smoothstep(0.07, 0.46 + p * 0.16, length(drift));
        recoil_haze = cloud * smoothstep(0.10, 0.30, p)
            * (1.0 - smoothstep(0.52, 1.0, p)) * (0.24 + smoke * 0.60);
    }

    vec2 spark_grid = contact_q * 15.0
        + vec2(elapsed * 0.22, -elapsed * 0.16);
    vec2 spark_cell = floor(spark_grid);
    vec2 spark_point = fract(spark_grid) - vec2(0.5);
    float spark_seed = phantom_hash(spark_cell + vec2(seed * 0.017, 8.3));
    float sparks = smoothstep(0.935, 0.994, spark_seed)
        * (1.0 - smoothstep(0.030, 0.14, length(spark_point)))
        * (1.0 - smoothstep(0.12, 0.58, length(contact_q)))
        * (impact_gate + miss_gate) * (1.0 - p);

    vec2 ground_q = (world_position - endpoint_ground) / w * vec2(1.0, 3.1);
    float ground_noise = phantom_fbm(ground_q * 5.0
        + vec2(elapsed * 0.12, -elapsed * 0.08));
    float ground_presence = charge_hint * 0.10
        + flight_gate * clamp((decoy_visibility_a + decoy_visibility_b) * 0.13
            + true_reveal * 0.20, 0.0, 0.32)
        + impact_gate * (1.0 - smoothstep(0.58, 1.0, p)) * 0.48
        + miss_gate * (1.0 - p) * 0.28;
    float ground_shadow = (1.0 - smoothstep(0.08,
        0.48 + ground_noise * 0.08, length(ground_q))) * ground_presence;

    vec3 neutral_tint = clamp(tint, vec3(0.72), vec3(1.18));
    vec3 midnight = vec3(0.060, 0.026, 0.19) * neutral_tint;
    vec3 indigo = vec3(0.17, 0.12, 0.55) * neutral_tint;
    vec3 spectral_blue = vec3(0.25, 0.61, 1.18) * neutral_tint;
    vec3 violet = vec3(0.56, 0.20, 0.90) * neutral_tint;
    vec3 pearl = vec3(1.08, 0.90, 1.30) * neutral_tint;
    vec3 decoy_cyan = vec3(0.32, 0.88, 1.22) * neutral_tint;
    vec3 decoy_rose = vec3(0.78, 0.35, 1.14) * neutral_tint;
    vec3 shield_blue = vec3(0.34, 0.79, 1.18);

    float source_layer = source_wisps + source_focus * 0.42 + fizzle_cloud;
    float decoy_layer_a = decoy_fill_a * 0.24
        + decoy_outline_a + decoy_silk_a * 0.52;
    float decoy_layer_b = decoy_fill_b * 0.24
        + decoy_outline_b + decoy_silk_b * 0.52;
    float true_layer = true_body + true_dark_face * 0.18
        + true_outline * 0.26 + true_edge * 0.44;
    float after_layer = after_outline_a + after_outline_b;
    float contact_layer = sweep_arc + close_flash + sparks
        + recoil_haze * 0.40 + ground_shadow * 0.18;
    float color_weight = source_layer + decoy_layer_a + decoy_layer_b
        + true_layer + after_layer + contact_layer
        + decoy_mist_a * 0.18 + decoy_mist_b * 0.18;
    vec3 color = (mix(midnight, violet, 0.42) * source_layer
        + mix(midnight, decoy_cyan, 0.44) * decoy_fill_a * 0.24
        + decoy_cyan * decoy_outline_a
        + mix(decoy_cyan, pearl, 0.42) * decoy_silk_a * 0.52
        + mix(midnight, decoy_rose, 0.48) * decoy_fill_b * 0.24
        + decoy_rose * decoy_outline_b
        + mix(decoy_rose, pearl, 0.50) * decoy_silk_b * 0.52
        + mix(midnight, indigo, 0.56) * (true_body + true_dark_face * 0.18)
        + spectral_blue * (true_outline * 0.24 + true_edge * 0.36)
        + pearl * true_edge * (0.34 + critical * 0.10)
        + decoy_cyan * after_outline_a * 0.74
        + decoy_rose * after_outline_b * 0.72
        + violet * (sweep_arc * 0.54 + recoil_haze * 0.16)
        + pearl * (close_flash * 0.62 + sparks * 0.58)
        + midnight * ground_shadow * 0.18
        + decoy_cyan * decoy_mist_a * 0.09
        + decoy_rose * decoy_mist_b * 0.09) / max(color_weight, 0.001);
    color = mix(color, shield_blue,
        clamp((shielded + blocked) * (true_body + sweep_arc + close_flash) * 0.20,
            0.0, 0.36));

    float alpha = source_wisps * 0.30 + source_focus * 0.24 + fizzle_cloud * 0.32
        + decoy_fill_a * 0.28 + decoy_outline_a * 0.62 + decoy_silk_a * 0.72
        + decoy_fill_b * 0.26 + decoy_outline_b * 0.60 + decoy_silk_b * 0.68
        + decoy_mist_a * 0.15 + decoy_mist_b * 0.14
        + true_body * 0.56 + true_dark_face * 0.14
        + true_outline * 0.28 + true_edge * 0.68
        + after_outline_a * 0.44 + after_outline_b * 0.40
        + sweep_arc * 0.50 + close_flash * 0.40 + recoil_haze * 0.22
        + sparks * 0.46 + ground_shadow * 0.15;
    float carrier_edge = smoothstep(0.0, 0.024, carrier_uv.x)
        * smoothstep(0.0, 0.024, carrier_uv.y)
        * smoothstep(0.0, 0.024, 1.0 - carrier_uv.x)
        * smoothstep(0.0, 0.024, 1.0 - carrier_uv.y);
    COLOR = vec4(color, min(alpha, 0.88) * carrier_edge * COLOR.a);
}
