shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec2 origin = vec2(0.0);
uniform vec2 aim = vec2(1.0, 0.0);
uniform vec2 endpoint = vec2(1.0, 0.0);
uniform vec2 direction = vec2(1.0, 0.0);
uniform float tile_width = 96.0;
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(1.0);
uniform float hit = 0.0;
uniform float critical = 0.0;
uniform float blocked = 0.0;
uniform float shielded = 0.0;
varying vec2 local_uv;
varying vec2 local_position;

void vertex() {
    local_position = VERTEX;
    local_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
}

float hash21(vec2 p) {
    p = fract(p * vec2(139.27, 317.69));
    p += dot(p, p + 35.83 + seed * 0.017);
    return fract(p.x * p.y);
}

float value_noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
        mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0)), f.x), f.y);
}

float smoke_fbm(vec2 p) {
    float sum = value_noise(p) * 0.52;
    sum += value_noise(p * 2.03 + vec2(7.3, -4.1)) * 0.27;
    sum += value_noise(p * 4.17 + vec2(-3.8, 11.6)) * 0.14;
    sum += value_noise(p * 8.11 + vec2(13.2, 5.7)) * 0.07;
    return sum;
}

void fragment() {
    float width = max(tile_width, 1.0);
    vec2 axis = length(direction) > 0.001 ? normalize(direction) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-axis.y, axis.x);
    float charge_gate = 1.0 - step(0.5, phase);
    float flight_gate = step(0.5, phase) * (1.0 - step(1.5, phase));
    float impact_gate = step(1.5, phase) * (1.0 - step(2.5, phase));
    float miss_gate = step(2.5, phase) * (1.0 - step(3.5, phase));
    float fizzle_gate = step(3.5, phase);

    vec2 charge_center = origin + tangent * width * 0.055;
    vec2 charge_p = (local_position - charge_center) / width;
    float charge_radius = mix(0.075, 0.185, phase_progress);
    float charge_noise = smoke_fbm(charge_p * 6.2
        + vec2(-elapsed * 0.72, elapsed * 0.47));
    float charge_distance = length(charge_p * vec2(1.0, 1.08));
    float charge_cloud = 1.0 - smoothstep(charge_radius * 0.54,
        charge_radius * (0.90 + charge_noise * 0.24), charge_distance);
    float charge_density = charge_cloud * (0.42 + charge_noise * 0.58)
        * smoothstep(0.0, 0.16, phase_progress) * charge_gate;

    float travel = phase_progress * phase_progress * (3.0 - 2.0 * phase_progress);
    vec2 flight_center = mix(origin + tangent * width * 0.055, endpoint, travel);
    vec2 flight_delta = (local_position - flight_center) / width;
    float flight_x = dot(flight_delta, axis);
    float flight_y = dot(flight_delta, tangent);
    float body_noise = smoke_fbm(vec2(flight_x * 3.7 - elapsed * 1.18,
        flight_y * 5.9 + elapsed * 0.29));
    float curl_noise = smoke_fbm(vec2(flight_x * 8.1 + elapsed * 0.37,
        flight_y * 9.6 - elapsed * 0.51));
    float body_warp = (body_noise - 0.5) * 0.12
        + sin(flight_x * 11.0 - elapsed * 3.1) * 0.022;
    vec2 body_q = vec2((flight_x + 0.055) * 0.67,
        (flight_y - body_warp) * 1.34);
    float body_radius = length(body_q);
    float body_edge = 0.190 + (body_noise - 0.5) * 0.092;
    float main_mass = 1.0 - smoothstep(body_edge * 0.50, body_edge, body_radius);
    float upper_lobe = 1.0 - smoothstep(0.055, 0.145 + curl_noise * 0.035,
        length(vec2((flight_x + 0.12) * 0.82, flight_y - 0.090 - body_warp * 0.42)));
    float lower_lobe = 1.0 - smoothstep(0.045, 0.125 + body_noise * 0.030,
        length(vec2((flight_x - 0.015) * 0.88, flight_y + 0.095 - body_warp * 0.30)));
    float body_mass = max(main_mass, max(upper_lobe * 0.78, lower_lobe * 0.58));
    float swirl_bands = 0.5 + 0.5 * sin(atan(body_q.y, body_q.x) * 2.5
        - body_radius * 25.0 + elapsed * 4.0 + curl_noise * 4.2);
    float body_depth = body_mass * (0.43 + body_noise * 0.31
        + curl_noise * 0.14 + swirl_bands * 0.12);
    float body_inner = 1.0 - smoothstep(body_edge * 0.20, body_edge * 0.62, body_radius);
    float broken_edge = smoothstep(0.49, 0.75, curl_noise)
        * smoothstep(-0.11, 0.16, flight_y - body_warp)
        * (0.38 + 0.62 * smoothstep(-0.20, 0.12, flight_x));
    float body_rim = max(0.0, body_mass - body_inner) * broken_edge * flight_gate;
    float upper_contour = (1.0 - smoothstep(0.018, 0.072,
        abs(body_radius - body_edge * 0.76)))
        * smoothstep(0.012, 0.15, flight_y - body_warp)
        * smoothstep(0.44, 0.72, curl_noise)
        * smoothstep(-0.18, 0.16, flight_x) * flight_gate;
    float fold_highlight = (1.0 - smoothstep(0.020, 0.065,
        abs(body_radius - body_edge * (0.38 + curl_noise * 0.20))))
        * smoothstep(0.52, 0.86, swirl_bands)
        * smoothstep(-0.06, 0.16, flight_y - body_warp) * flight_gate;
    float lower_shadow = body_mass * smoothstep(0.015, 0.16,
        body_warp - flight_y) * (0.46 + (1.0 - curl_noise) * 0.54) * flight_gate;
    float body_outer = body_depth * flight_gate;
    float body_glow = exp(-body_radius * 10.5)
        * (0.28 + body_noise * 0.24 + swirl_bands * 0.22) * flight_gate;
    float inner_fold = body_inner * (0.38 + (1.0 - curl_noise) * 0.62)
        * (0.38 + swirl_bands * 0.62) * flight_gate;

    float behind = -flight_x;
    float tail_noise = smoke_fbm(vec2(behind * 3.1 - elapsed * 1.62,
        flight_y * 7.4 + elapsed * 0.44));
    float tail_wave = sin(behind * 9.5 - elapsed * 4.1 + tail_noise * 3.2)
        * (0.018 + behind * 0.032);
    float tail_width = max(0.030, 0.070 + behind * 0.125 + (tail_noise - 0.5) * 0.060);
    float tail_shape = 1.0 - smoothstep(tail_width * 0.34, tail_width,
        abs(flight_y - tail_wave));
    float tail_window = step(0.018, behind)
        * (1.0 - smoothstep(0.72, 1.30, behind));
    float tail = tail_shape * tail_window * (0.46 + tail_noise * 0.54) * flight_gate;
    float wisp_a = (1.0 - smoothstep(0.022, 0.082,
        abs(flight_y - tail_wave - 0.080 - behind * 0.025)))
        * tail_window * (0.24 + tail_noise * 0.40) * flight_gate;
    float wisp_b = (1.0 - smoothstep(0.018, 0.068,
        abs(flight_y - tail_wave + 0.065 + behind * 0.018)))
        * tail_window * (0.20 + (1.0 - tail_noise) * 0.34) * flight_gate;
    float tail_fold = (1.0 - smoothstep(0.020, 0.060,
        abs(flight_y - tail_wave * 0.55 + sin(behind * 15.0 + elapsed * 2.6) * 0.045)))
        * tail_window * smoothstep(0.38, 0.78, tail_noise) * flight_gate;
    float front_light = smoothstep(-0.12, 0.16, flight_x)
        * smoothstep(0.015, 0.16, flight_y - body_warp) * body_outer;

    vec2 ember_space = vec2(behind * 8.0 - elapsed * 0.42,
        (flight_y + elapsed * 0.035) * 12.0);
    vec2 ember_cell = floor(ember_space);
    vec2 ember_point = fract(ember_space) - vec2(0.5);
    float ember_seed = hash21(ember_cell + vec2(seed * 0.031, 4.7));
    ember_point -= vec2(ember_seed - 0.5,
        hash21(ember_cell + vec2(9.2, seed * 0.017)) - 0.5) * 0.36;
    float ember = smoothstep(0.955, 0.997, ember_seed)
        * (1.0 - smoothstep(0.035, 0.15, length(ember_point)))
        * step(0.01, behind) * (1.0 - smoothstep(0.18, 0.92, behind))
        * flight_gate;

    vec2 miss_center = endpoint + axis * width * phase_progress * 0.30;
    vec2 miss_delta = (local_position - miss_center) / width;
    float miss_x = dot(miss_delta, axis);
    float miss_y = dot(miss_delta, tangent);
    float miss_noise = smoke_fbm(vec2(miss_x * 4.0 - elapsed * 1.8,
        miss_y * 6.4 + elapsed * 0.36));
    float miss_radius = length(vec2(miss_x, miss_y * 1.20));
    float miss_edge = 0.14 + (miss_noise - 0.5) * 0.075;
    float miss_body = (1.0 - smoothstep(miss_edge * 0.62, miss_edge, miss_radius))
        * (0.42 + miss_noise * 0.58);
    float miss_behind = -miss_x;
    float miss_tail_width = max(0.018, 0.045 + miss_behind * 0.095
        + (miss_noise - 0.5) * 0.045);
    float miss_tail = (1.0 - smoothstep(miss_tail_width * 0.42, miss_tail_width,
        abs(miss_y - sin(miss_behind * 8.0 - elapsed * 4.3) * 0.035)))
        * step(0.01, miss_behind) * (1.0 - smoothstep(0.58, 1.08, miss_behind));
    float miss_fade = 1.0 - phase_progress;
    miss_body *= miss_gate * miss_fade;
    miss_tail *= miss_gate * miss_fade * (0.36 + miss_noise * 0.64);

    vec2 impact_center = mix(aim, endpoint, blocked);
    vec2 impact_p = (local_position - impact_center) / width;
    float impact_forward = dot(impact_p, axis);
    float impact_side = dot(impact_p, tangent);
    vec2 impact_shape = vec2(impact_forward * mix(1.0, 1.70, blocked),
        impact_side * mix(1.0, 0.72, blocked));
    float impact_radius = length(impact_shape);
    float impact_noise = smoke_fbm(impact_shape * 4.6
        + vec2(elapsed * 0.42, -elapsed * 0.31));
    float expansion = 0.145 + phase_progress * 0.39;
    float impact_cloud = 1.0 - smoothstep(expansion * 0.34,
        expansion * (0.86 + impact_noise * 0.23), impact_radius);
    float blocked_backwash = mix(1.0,
        1.0 - smoothstep(0.015, 0.29, impact_forward), blocked);
    float spiral = 0.5 + 0.5 * sin(atan(impact_shape.y, impact_shape.x) * 3.0
        - impact_radius * 21.0 + elapsed * 3.5 + impact_noise * 4.3);
    float contact_truth = max(hit, blocked);
    float impact_fade = 1.0 - smoothstep(0.58, 1.0, phase_progress);
    float impact_density = impact_cloud * (0.54 + spiral * 0.25 + impact_noise * 0.21)
        * blocked_backwash * (1.0 - phase_progress * 0.48)
        * impact_gate * contact_truth * impact_fade;
    float impact_inner = 1.0 - smoothstep(expansion * 0.18,
        expansion * 0.57, impact_radius);
    float impact_rim = max(0.0, impact_cloud - impact_inner)
        * blocked_backwash * impact_gate * contact_truth * impact_fade;
    float inward_shadow = exp(-impact_radius * 8.2) * (0.55 + impact_noise * 0.45)
        * impact_gate * contact_truth * impact_fade;
    float inward_fold = impact_cloud * smoothstep(0.42, 0.83, spiral)
        * smoothstep(0.35, 0.78, impact_noise)
        * impact_gate * contact_truth * impact_fade;
    vec2 spark_grid = impact_p * 15.0 + vec2(elapsed * 0.31, -elapsed * 0.24);
    vec2 spark_cell = fract(spark_grid) - vec2(0.5);
    float spark_seed = hash21(floor(spark_grid));
    float sparks = smoothstep(0.94, 0.995, spark_seed)
        * (1.0 - smoothstep(0.025, 0.12, length(spark_cell)))
        * impact_cloud * impact_gate * contact_truth * (1.0 - phase_progress);

    vec2 fizzle_p = (local_position - charge_center) / width;
    float fizzle_noise = smoke_fbm(fizzle_p * 5.2
        + vec2(elapsed * 0.55, elapsed * 0.22));
    float fizzle_radius = 0.13 + phase_progress * 0.18;
    float fizzle_cloud = 1.0 - smoothstep(fizzle_radius * 0.46,
        fizzle_radius * (0.88 + fizzle_noise * 0.22), length(fizzle_p));
    float fizzle_density = fizzle_cloud * (0.38 + fizzle_noise * 0.62)
        * fizzle_gate * (1.0 - phase_progress);

    vec3 neutral_tint = clamp(tint, vec3(0.72), vec3(1.18));
    vec3 deep_plum = vec3(0.075, 0.014, 0.105) * neutral_tint;
    vec3 warm_violet = vec3(0.37, 0.055, 0.48) * neutral_tint;
    vec3 rose_edge = vec3(0.68, 0.13, 0.56) * neutral_tint;
    vec3 lavender = vec3(0.78, 0.48, 1.10) * neutral_tint;
    vec3 shield_lilac = vec3(0.49, 0.72, 1.10);

    float smoke_density = charge_density + body_outer + inner_fold * 0.34 + tail * 0.84
        + (wisp_a + wisp_b) * 0.42 + tail_fold * 0.28
        + miss_body * 0.84 + miss_tail * 0.62
        + impact_density + fizzle_density;
    vec3 color = mix(deep_plum, warm_violet,
        clamp(smoke_density * 0.78 + body_noise * body_outer * 0.14, 0.0, 1.0));
    color += rose_edge * (body_rim * 0.34 + tail_fold * 0.12
        + impact_rim * (0.32 + critical * 0.18));
    color += lavender * (body_glow * 0.52 + front_light * 0.25
        + upper_contour * 0.72 + fold_highlight * 0.48
        + charge_density * 0.16 + ember * 0.78 + sparks * 0.62
        + impact_density * 0.08 + inward_fold * 0.10);
    color = mix(color, shield_lilac,
        clamp(shielded * (impact_density + impact_rim) * 0.26
            + blocked * impact_rim * 0.18, 0.0, 0.38));
    color = mix(color, deep_plum * 0.48,
        clamp(inward_shadow * 0.32 + inner_fold * 0.10
            + lower_shadow * 0.34, 0.0, 0.48));

    float alpha = charge_density * 0.52 + body_outer * 0.82 + body_rim * 0.22
        + upper_contour * 0.34 + fold_highlight * 0.24 + inner_fold * 0.18
        + tail * 0.58 + (wisp_a + wisp_b) * 0.24
        + tail_fold * 0.14 + ember * 0.54
        + miss_body * 0.55 + miss_tail * 0.38
        + impact_density * 0.68 + impact_rim * 0.20 + inward_shadow * 0.20
        + inward_fold * 0.15
        + sparks * 0.48 + fizzle_density * 0.42;
    vec2 carrier_edge = smoothstep(vec2(0.0), vec2(0.045), local_uv)
        * smoothstep(vec2(0.0), vec2(0.045), vec2(1.0) - local_uv);
    COLOR = vec4(color, min(alpha, 0.84) * carrier_edge.x * carrier_edge.y * COLOR.a);
}
