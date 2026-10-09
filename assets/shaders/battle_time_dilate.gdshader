shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float flight_progress : hint_range(0.0, 1.0) = 0.0;
uniform float recovery_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec2 origin = vec2(0.0);
uniform vec2 endpoint = vec2(1.0, 0.0);
uniform vec2 endpoint_ground = vec2(1.0, 0.0);
uniform vec2 direction = vec2(1.0, 0.0);
uniform float tile_width = 96.0;
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(1.0);
uniform sampler2D apparition_texture : source_color, filter_linear_mipmap, repeat_disable;
uniform float released = 1.0;
uniform float hit = 0.0;
uniform float critical = 0.0;
uniform float blocked = 0.0;
uniform float shielded = 0.0;

varying vec2 world_position;
varying vec2 carrier_uv;

void vertex() {
    world_position = VERTEX;
    carrier_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
}

float time_hash(vec2 p) {
    p = fract(p * vec2(163.31, 277.97));
    p += dot(p, p.yx + 29.41 + seed * 0.011);
    return fract(p.x * p.y);
}

float segment_distance(vec2 p, vec2 a, vec2 b) {
    vec2 d = b - a;
    return length(p - a - d * clamp(dot(p - a, d) / max(dot(d, d), 0.00001), 0.0, 1.0));
}

float soft_segment(vec2 p, vec2 a, vec2 b, float width) {
    return 1.0 - smoothstep(width * 0.34, width, segment_distance(p, a, b));
}

float ring_line(float radius, float target, float width) {
    return 1.0 - smoothstep(width * 0.34, width, abs(radius - target));
}

float pendulum_shape(vec2 q, float angle, float echo_scale) {
    vec2 pivot = vec2(0.0, -0.30);
    vec2 arm = vec2(sin(angle), cos(angle)) * 0.46 * echo_scale;
    float rod = soft_segment(q, pivot, pivot + arm, 0.015 + (1.0 - echo_scale) * 0.010);
    float bob_r = length(q - pivot - arm);
    float bob = ring_line(bob_r, 0.082 * echo_scale, 0.034);
    float bob_core = exp(-bob_r * 24.0) * 0.42;
    return rod * 0.70 + bob + bob_core;
}

float hourglass_outline(vec2 q) {
    vec2 h = vec2(q.x, (q.y - 0.015) / 0.92);
    float vertical_gate = smoothstep(-0.47, -0.40, h.y)
        * (1.0 - smoothstep(0.40, 0.47, h.y));
    float side_width = 0.075 + 0.29 * pow(abs(h.y) / 0.46, 0.78);
    float sides = (1.0 - smoothstep(0.012, 0.037, abs(abs(h.x) - side_width))) * vertical_gate;
    float top = soft_segment(h, vec2(-0.36, -0.46), vec2(0.36, -0.46), 0.036);
    float bottom = soft_segment(h, vec2(-0.36, 0.46), vec2(0.36, 0.46), 0.036);
    float shoulders = ring_line(length(vec2(h.x, (abs(h.y) - 0.40) * 2.4)), 0.34, 0.030);
    shoulders *= smoothstep(0.30, 0.44, abs(h.y));
    return max(max(sides, top + bottom), shoulders);
}

void fragment() {
    float w = max(tile_width, 1.0);
    float p = clamp(phase_progress, 0.0, 1.0);
    float charge_gate = 1.0 - step(0.5, phase);
    float flight_gate = step(0.5, phase) * (1.0 - step(1.5, phase));
    float impact_gate = step(1.5, phase) * (1.0 - step(2.5, phase));
    float miss_gate = step(2.5, phase) * (1.0 - step(3.5, phase));
    float fizzle_gate = step(3.5, phase);

    vec2 axis = length(direction) > 0.001 ? normalize(direction) : vec2(1.0, 0.0);
    vec2 source_q = (world_position - origin) / w;
    float source_r = length(source_q);
    float source_angle = atan(source_q.y, source_q.x);
    float source_ticks = pow(max(0.0, sin(source_angle * 12.0 + seed * 0.03)), 18.0)
        * ring_line(source_r, 0.18, 0.050)
        * charge_gate * smoothstep(0.04, 0.82, p);
    float source_focus = exp(-source_r * 25.0) * charge_gate * smoothstep(0.18, 0.90, p);
    float fizzle_noise = time_hash(floor(source_q * 14.0 + elapsed * vec2(0.5, -0.3)));
    float fizzle = smoothstep(0.70, 0.96, fizzle_noise)
        * (1.0 - smoothstep(0.06, 0.38 + p * 0.13, source_r))
        * fizzle_gate * (1.0 - p);

    vec2 route = endpoint - origin;
    float route_length = max(length(route), 0.001);
    vec2 route_axis = route / route_length;
    vec2 route_normal = vec2(-route_axis.y, route_axis.x);
    vec2 route_delta = world_position - origin;
    float route_along = dot(route_delta, route_axis) / route_length;
    float route_cross = dot(route_delta, route_normal) / w;
    float head = clamp(flight_progress, 0.0, 1.0);
    float travel_ribbon = ring_line(abs(route_cross
        - sin(route_along * 8.0 + seed * 0.02) * 0.040), 0.0, 0.035);
    travel_ribbon *= smoothstep(head - 0.32, head - 0.05, route_along)
        * (1.0 - smoothstep(head, head + 0.04, route_along)) * flight_gate;
    float travel_head = exp(-length(vec2((route_along - head) * route_length / w, route_cross)) * 21.0)
        * flight_gate;

    // The clock face remains upright so its silhouette is legible from every cast direction.
    vec2 q = (world_position - endpoint) / w;
    float staged = floor(clamp(flight_progress, 0.0, 0.999) * 6.0) / 5.0;
    float arrival = flight_gate * smoothstep(0.0, 0.90, staged)
        + impact_gate + miss_gate;
    float fade = flight_gate + impact_gate * (1.0 - smoothstep(0.68, 1.0, p))
        + miss_gate * (1.0 - p);
    float dial_r = length(q * vec2(1.0, 1.04));
    float dial_angle = atan(q.y, q.x);

    float glass_disc = (1.0 - smoothstep(0.49, 0.61, dial_r)) * arrival * fade;
    float glass_edge = ring_line(dial_r, 0.58, 0.058) * arrival * fade;
    float inner_bevel = ring_line(dial_r, 0.49, 0.040) * arrival * fade;
    float glass_glint = glass_disc * (1.0 - smoothstep(0.018, 0.095,
        abs(q.y + q.x * 0.48 + 0.18))) * smoothstep(-0.52, 0.08, q.x);

    float major_ticks = pow(max(0.0, sin(dial_angle * 6.0)), 26.0)
        * ring_line(dial_r, 0.505, 0.085) * arrival * fade;
    float minor_ticks = pow(max(0.0, sin(dial_angle * 18.0 + 0.12)), 34.0)
        * ring_line(dial_r, 0.535, 0.050) * arrival * fade;
    float tick_dust = (major_ticks + minor_ticks * 0.58)
        * (0.62 + 0.38 * time_hash(floor(q * 36.0) + vec2(seed * 0.01)));

    float flight_clock = staged * 2.35 + seed * 0.014;
    float stop_angle = sin(flight_clock * 3.14159265) * 0.62;
    float frozen = impact_gate * (1.0 - smoothstep(0.24, 0.34, p));
    float catch_up = impact_gate * smoothstep(0.30, 0.82, p);
    float main_angle = stop_angle + catch_up * 2.20;
    float echo_angle_a = stop_angle - 0.42 + floor(catch_up * 5.0) * 0.32;
    float echo_angle_b = stop_angle + 0.50 + floor(catch_up * 8.0) * 0.22;
    float pendulum = pendulum_shape(q, main_angle, 1.0) * arrival * fade;
    float echo_a = pendulum_shape(q + axis * 0.022, echo_angle_a, 0.94)
        * arrival * fade * (0.54 - frozen * 0.10);
    float echo_b = pendulum_shape(q - axis * 0.028, echo_angle_b, 0.88)
        * arrival * fade * (0.42 - frozen * 0.08);

    // The painted broken chronometer carries the readable brass, glass and
    // hourglass forms. Separate UV regions lag and catch up at different rates;
    // late recovery scatters them into clockwork fragments.
    float art_formed = clamp(flight_gate * flight_progress + impact_gate + miss_gate, 0.0, 1.0);
    float art_scale = mix(0.87, 1.0, smoothstep(0.02, 0.84, art_formed));
    vec2 art_q = (q - vec2(0.0, 0.15)) / art_scale + vec2(0.0, 0.15);
    vec2 art_uv = (art_q - vec2(-0.775, -0.625)) / vec2(1.55);
    float left_layer = 1.0 - smoothstep(0.44, 0.58, art_uv.x);
    float right_layer = smoothstep(0.56, 0.70, art_uv.x);
    float crown_layer = 1.0 - smoothstep(0.32, 0.53, art_uv.y);
    float delayed_a = floor(clamp(flight_progress, 0.0, 0.999) * 5.0) / 4.0;
    float delayed_b = floor(clamp(flight_progress, 0.0, 0.999) * 9.0) / 8.0;
    art_uv.x += sin(delayed_a * 6.28318 + catch_up * 8.0 + seed * 0.01)
        * 0.012 * left_layer;
    art_uv.y += cos(delayed_b * 6.28318 + catch_up * 11.0 + seed * 0.013)
        * 0.010 * right_layer;
    art_uv += vec2(-0.006, 0.008) * crown_layer
        * sin(staged * 9.0 + catch_up * 7.0);
    vec2 art_cell = floor(art_uv * vec2(11.0, 11.0));
    float art_cell_hash = time_hash(art_cell + vec2(seed * 0.01, 19.0));
    float scatter = impact_gate * smoothstep(0.52, 1.0, p);
    vec2 from_center = art_uv - vec2(0.5);
    art_uv += normalize(from_center + vec2(0.001))
        * (0.025 + art_cell_hash * 0.13) * scatter * scatter;
    float art_noise = time_hash(floor(art_uv * 34.0) + vec2(seed * 0.01));
    float reveal_line = 1.06 - art_formed * 1.22;
    float art_reveal = smoothstep(reveal_line - 0.050, reveal_line + 0.055,
        art_uv.y + art_noise * 0.040);
    float art_dissolve = smoothstep(scatter * 1.30 - 0.24,
        scatter * 1.30 + 0.15, art_noise);
    vec4 apparition = texture(apparition_texture, art_uv);
    float art_bounds = step(0.0, art_uv.x) * step(art_uv.x, 1.0)
        * step(0.0, art_uv.y) * step(art_uv.y, 1.0);
    float art_alpha = apparition.a * art_bounds * art_reveal * art_dissolve
        * fade * released * 0.91;
    float glass_pulse = 0.5 + 0.5 * sin(elapsed * 2.0 + delayed_b * 5.0);
    vec3 art_color = apparition.rgb
        + vec3(0.10, 0.055, 0.012) * glass_pulse * right_layer * art_alpha
        + vec3(0.22, 0.10, 0.02) * scatter * (1.0 - art_noise);

    float hourglass = hourglass_outline(q) * arrival * fade;
    vec2 h = vec2(q.x, (q.y - 0.015) / 0.92);
    float hourglass_width = 0.055 + 0.25 * pow(abs(h.y) / 0.46, 0.78);
    float hourglass_inside = (1.0 - smoothstep(hourglass_width - 0.025,
        hourglass_width + 0.010, abs(h.x)))
        * smoothstep(-0.43, -0.37, h.y) * (1.0 - smoothstep(0.37, 0.43, h.y));
    float sand_clock = flight_gate * staged * 0.52 + impact_gate * mix(0.52, 1.0, catch_up)
        + miss_gate * p;
    float upper_sand_level = mix(-0.18, -0.41, sand_clock);
    float lower_sand_level = mix(0.40, 0.10, sand_clock);
    float upper_sand = hourglass_inside * (1.0 - smoothstep(upper_sand_level - 0.025,
        upper_sand_level + 0.025, h.y)) * smoothstep(-0.43, -0.36, h.y);
    float lower_sand = hourglass_inside * smoothstep(lower_sand_level - 0.030,
        lower_sand_level + 0.030, h.y) * (1.0 - smoothstep(0.35, 0.43, h.y));
    float sand_stream = (1.0 - smoothstep(0.009, 0.030, abs(h.x
        - sin(elapsed * 5.0 + seed) * 0.009)))
        * smoothstep(-0.13, -0.03, h.y) * (1.0 - smoothstep(0.08, 0.20, h.y));
    sand_stream *= arrival * fade * (0.52 + catch_up * 0.48);

    float outer_ribbon = ring_line(dial_r,
        0.69 + 0.035 * sin(dial_angle * 3.0 - elapsed * (0.35 + catch_up * 2.4)), 0.045);
    outer_ribbon *= pow(max(0.0, sin(dial_angle * 2.5 + elapsed * 0.4)), 4.0)
        * arrival * fade;
    float inner_ribbon = ring_line(dial_r,
        0.35 + 0.025 * sin(dial_angle * 4.0 + elapsed * (0.28 + catch_up * 2.8)), 0.030);
    inner_ribbon *= pow(max(0.0, sin(dial_angle * 3.0 - 0.8)), 5.0)
        * arrival * fade;

    float grains = 0.0;
    for (int grain = 0; grain < 20; grain++) {
        float i = float(grain);
        float identity = time_hash(vec2(i + 3.7, seed * 0.01));
        float grain_step = floor(clamp(flight_progress, 0.0, 0.999)
            * (3.0 + mod(i, 4.0))) / (2.0 + mod(i, 4.0));
        float fall = flight_gate * grain_step + impact_gate * mix(0.48, 1.0, catch_up)
            + miss_gate * p;
        float angle = i * 2.23 + seed * 0.02 + catch_up * (1.5 + identity * 2.0);
        vec2 at = vec2(cos(angle), sin(angle) * 0.76)
            * (0.28 + identity * 0.46 + fall * 0.10);
        at.y += (identity - 0.5) * 0.18;
        float grain_fade = fade * (0.52 + identity * 0.48);
        grains += exp(-length(q - at) * (76.0 + identity * 46.0)) * grain_fade;
    }

    float contact_flash = exp(-length(q * vec2(1.0, 1.22)) * 8.5)
        * impact_gate * sin(clamp(p / 0.32, 0.0, 1.0) * 3.14159265);
    float catch_trail = ring_line(dial_r, 0.28 + catch_up * 0.45, 0.070)
        * impact_gate * smoothstep(0.30, 0.56, p) * (1.0 - p)
        * pow(max(0.0, sin(dial_angle * 4.0 - catch_up * 10.0)), 4.0);
    float miss_wobble = miss_gate * (1.0 - p)
        * soft_segment(q, vec2(-0.60, -0.14 + p * 0.12),
            vec2(0.57, 0.12 + p * 0.20), 0.060);

    vec2 ground_q = (world_position - endpoint_ground) / w * vec2(1.0, 3.4);
    float ground_echo = ring_line(length(ground_q), 0.30 + contact_flash * 0.20, 0.080)
        * contact_flash;

    vec3 neutral_tint = clamp(tint, vec3(0.74), vec3(1.16));
    vec3 smoked_glass = vec3(0.10, 0.035, 0.015) * neutral_tint;
    vec3 deep_amber = vec3(0.28, 0.085, 0.015) * neutral_tint;
    vec3 amber = vec3(1.18, 0.46, 0.055) * neutral_tint;
    vec3 pale_sand = vec3(1.46, 1.06, 0.42);
    vec3 glass_glow = vec3(1.06, 0.72, 0.32);
    vec3 violet_shadow = vec3(0.34, 0.13, 0.55) * neutral_tint;
    vec3 shield_blue = vec3(0.38, 0.78, 1.18);
    float glass_weight = glass_disc * 0.035 + glass_edge * 0.075 + inner_bevel * 0.050;
    float dark_weight = fizzle + echo_a * 0.16 + echo_b * 0.14
        + pendulum * 0.14 + glass_disc * 0.040;
    float amber_weight = source_ticks + travel_ribbon * 0.58 + glass_edge * 0.070
        + inner_bevel * 0.060 + hourglass * 0.050 + pendulum * 0.20
        + outer_ribbon * 0.76 + inner_ribbon * 0.56 + miss_wobble * 0.48;
    float light_weight = source_focus * 0.62 + travel_head * 0.76 + glass_glint * 0.42
        + tick_dust * 0.82 + upper_sand * 0.64 + lower_sand * 0.74
        + sand_stream * 0.88 + grains * 0.84
        + contact_flash * (0.70 + critical * 0.18) + catch_trail + ground_echo * 0.60;
    vec3 light_color = mix(pale_sand, shield_blue,
        clamp(blocked + shielded, 0.0, 1.0) * 0.50);
    vec3 color = (mix(smoked_glass, glass_glow, 0.48) * glass_weight
        + mix(deep_amber, violet_shadow, 0.30) * dark_weight
        + amber * amber_weight + light_color * light_weight)
        / max(glass_weight + dark_weight + amber_weight + light_weight, 0.001);
    float alpha = fizzle * 0.34 + source_ticks * 0.52 + source_focus * 0.60
        + travel_ribbon * 0.40 + travel_head * 0.72 + glass_disc * 0.018
        + glass_edge * 0.060 + inner_bevel * 0.040 + glass_glint * 0.060
        + major_ticks * 0.14 + minor_ticks * 0.11 + pendulum * 0.18
        + echo_a * 0.12 + echo_b * 0.10 + hourglass * 0.045
        + upper_sand * 0.30 + lower_sand * 0.42 + sand_stream * 0.72
        + outer_ribbon * 0.58 + inner_ribbon * 0.46 + grains * 0.78
        + contact_flash * 0.44 + catch_trail * 0.62 + miss_wobble * 0.34
        + ground_echo * 0.42;
    vec2 edge = smoothstep(vec2(0.0), vec2(0.036), carrier_uv)
        * smoothstep(vec2(0.0), vec2(0.036), vec2(1.0) - carrier_uv);
    float fx_alpha = min(alpha, 0.80);
    float combined_alpha = art_alpha + fx_alpha * (1.0 - art_alpha);
    vec3 combined_color = (art_color * art_alpha
        + color * fx_alpha * (1.0 - art_alpha)) / max(combined_alpha, 0.001);
    COLOR = vec4(combined_color, min(combined_alpha, 0.94) * edge.x * edge.y * COLOR.a);
}
