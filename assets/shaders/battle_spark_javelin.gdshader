shader_type canvas_item;
render_mode unshaded, blend_mix;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_width = 96.0;
uniform vec3 tint : source_color = vec3(1.0, 0.82, 0.16);
uniform vec2 direction = vec2(1.0, 0.0);
uniform vec2 origin = vec2(0.0);
uniform vec2 aim = vec2(0.0);
uniform vec2 endpoint = vec2(0.0);
uniform vec2 head = vec2(0.0);
uniform vec2 ground_center = vec2(0.0);
uniform vec2 impact_center = vec2(0.0);
uniform float body_length = 56.0;
uniform float body_width = 4.0;
uniform float body_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float filament_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float trail_length = 0.0;
uniform float contact_strength : hint_range(0.0, 1.0) = 0.0;
uniform float hit = 1.0;
uniform float blocked = 0.0;
uniform float shielded = 0.0;
uniform float critical = 0.0;
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);

varying vec2 local_position;
varying vec2 carrier_uv;

void vertex() {
    local_position = VERTEX;
    carrier_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
}

float spark_hash(float value) {
    return fract(sin(value * 73.17 + seed * 0.131) * 43758.5453);
}

float soft_window(float value, float low, float high, float feather) {
    return smoothstep(low - feather, low + feather, value)
        * (1.0 - smoothstep(high - feather, high + feather, value));
}

void fragment() {
    float w = max(tile_width, 1.0);
    vec2 axis = normalize(direction + vec2(0.0001, 0.0001));
    vec2 normal = vec2(-axis.y, axis.x);
    vec3 deep_teal = vec3(0.012, 0.16, 0.25);
    vec3 plasma_cyan = mix(vec3(0.025, 0.67, 0.86), tint * vec3(0.06, 0.59, 0.76), 0.05);
    vec3 cold_light = mix(vec3(0.23, 0.88, 1.0), vec3(0.18, 0.57, 0.96), shielded * 0.62);
    vec3 plasma_gold = mix(vec3(1.0, 0.39, 0.018), tint * vec3(0.98, 0.48, 0.035), 0.08);
    vec3 hot_light = vec3(1.0, 0.93, 0.62);
    vec3 color_sum = vec3(0.0);
    float alpha_sum = 0.0;

    vec2 delta = local_position - head;
    vec2 q = vec2(dot(delta, axis), dot(delta, normal));
    float wave = sin(q.x / w * 16.0 - elapsed * 19.0 + seed) * body_width * 0.16;
    float axial = soft_window(q.x, -body_length, w * 0.095, w * 0.032);
    float along = clamp((q.x + body_length) / max(body_length + w * 0.095, 1.0), 0.0, 1.0);
    float taper = 0.14 + 0.86 * pow(max(sin(along * 3.14159265), 0.0), 0.52);
    float sheath = exp(-pow(abs(q.y - wave) / max(body_width * taper * 3.0, 1.0), 1.25)) * axial;
    float cold_core = exp(-pow(abs(q.y - wave + body_width * 0.30)
        / max(body_width * taper * 1.65, 0.75), 1.35)) * axial;
    float thermal_core = exp(-pow(abs(q.y - wave) / max(body_width * taper * 0.82, 0.52), 1.42)) * axial;
    float white_core = exp(-pow(abs(q.y - wave - body_width * 0.06)
        / max(body_width * taper * 0.24, 0.38), 1.45)) * axial;
    float flicker = 0.78 + 0.22 * sin(elapsed * 43.0 + q.x / w * 21.0 + seed);
    float leading_band = exp(-pow((along - 0.76) / 0.12, 2.0));
    float sheath_layer = sheath * body_alpha * 0.14;
    float cold_layer = cold_core * body_alpha * 0.17;
    float thermal_layer = thermal_core * body_alpha * (0.38 + flicker * 0.08);
    float white_layer = white_core * body_alpha * (0.12 + leading_band * 0.18);
    color_sum += deep_teal * sheath_layer + plasma_cyan * cold_layer
        + plasma_gold * thermal_layer + hot_light * white_layer;
    alpha_sum += sheath_layer + cold_layer + thermal_layer + white_layer;

    float filament_signal = 0.0;
    for (int strand_index = 0; strand_index < 6; strand_index++) {
        float fi = float(strand_index);
        float h1 = spark_hash(fi + 2.1);
        float h2 = spark_hash(fi + 11.7);
        float h3 = spark_hash(fi + 19.4);
        float side = mod(fi, 2.0) < 0.5 ? -1.0 : 1.0;
        float strand_length = body_length + w * (0.18 + h1 * 0.34);
        float strand_axial = soft_window(q.x, -strand_length,
            body_length * mix(-0.18, 0.16, h3), w * (0.035 + h2 * 0.020));
        float back = clamp((-q.x) / max(strand_length, 1.0), 0.0, 1.0);
        float curve = side * w * (0.022 + back * (0.070 + h1 * 0.055));
        curve += sin(back * (6.0 + h2 * 8.0) + elapsed * (7.0 + h1 * 9.0)
            + fi * 1.67) * w * (0.011 + back * (0.024 + h3 * 0.015));
        curve += sin(back * 19.0 - elapsed * (4.0 + h2 * 3.0) + fi)
            * w * 0.006;
        float strand_width = w * (0.009 + h2 * 0.007) * mix(1.0, 0.50, back);
        float filament = exp(-pow(abs(q.y - curve) / max(strand_width, 0.58), 1.30))
            * strand_axial;
        float glow = exp(-pow(abs(q.y - curve) / max(strand_width * 2.7, 1.0), 1.22))
            * strand_axial;
        float filament_layer = filament * filament_alpha * (0.15 + h1 * 0.07);
        float glow_layer = glow * filament_alpha * 0.035;
        vec3 filament_color = mod(fi, 3.0) < 1.0 ? plasma_gold : plasma_cyan;
        color_sum += filament_color * filament_layer + deep_teal * glow_layer;
        alpha_sum += filament_layer + glow_layer;
        filament_signal += filament;

        if (strand_index < 4) {
            float root_x = -body_length * (0.22 + fi * 0.14);
            vec2 barb_root = head + axis * root_x + normal * curve;
            vec2 barb_axis = normalize(-axis * (0.42 + h1 * 0.18) + normal * side * 0.84);
            vec2 barb_normal = vec2(-barb_axis.y, barb_axis.x);
            vec2 barb_delta = local_position - barb_root;
            float barb_x = dot(barb_delta, barb_axis);
            float barb_y = dot(barb_delta, barb_normal);
            float barb_length = w * (0.075 + h2 * 0.075);
            float barb_axial = soft_window(barb_x, 0.0, barb_length, w * 0.016);
            float barb = exp(-pow(abs(barb_y)
                / max(w * (0.008 + h3 * 0.004), 0.52), 1.28)) * barb_axial;
            float barb_layer = barb * filament_alpha * 0.13;
            color_sum += filament_color * barb_layer;
            alpha_sum += barb_layer;
        }
    }

    vec2 lead_center = head + axis * w * 0.085;
    vec2 lead_delta = local_position - lead_center;
    float lead_point = exp(-pow(length(lead_delta) / (w * 0.046), 1.55));
    float lead_streak = exp(-pow(abs(dot(lead_delta, normal)) / (w * 0.010), 1.35))
        * soft_window(dot(lead_delta, axis), -w * 0.11, w * 0.045, w * 0.018);
    float lead_layer = (lead_point * 0.24 + lead_streak * 0.18) * body_alpha;
    color_sum += hot_light * lead_layer;
    alpha_sum += lead_layer;

    vec2 path_delta = local_position - origin;
    vec2 path_q = vec2(dot(path_delta, axis), dot(path_delta, normal));
    float path_t = clamp(path_q.x / max(trail_length, 1.0), 0.0, 1.0);
    float path_window = soft_window(path_q.x, 0.0, trail_length, w * 0.050);
    float trail_gate = min(trail_length / (w * 0.25), 1.0);
    float core_path_curve = sin(path_t * 10.5 + elapsed * 15.0 + seed) * w * 0.012
        + sin(path_t * 27.0 - elapsed * 8.0 + seed * 0.37) * w * 0.005;
    float path_haze = exp(-pow(abs(path_q.y - core_path_curve)
        / max(w * 0.052, 1.0), 1.22)) * path_window * trail_gate;
    float path_core = exp(-pow(abs(path_q.y - core_path_curve)
        / max(w * 0.019, 0.85), 1.34)) * path_window * trail_gate;
    float path_hot = exp(-pow(abs(path_q.y - core_path_curve - w * 0.002)
        / max(w * 0.0075, 0.55), 1.42)) * path_window * trail_gate;
    float path_haze_layer = path_haze * filament_alpha * 0.026;
    float path_core_layer = path_core * filament_alpha * 0.34;
    float path_hot_layer = path_hot * filament_alpha * 0.26;
    color_sum += deep_teal * path_haze_layer + plasma_gold * path_core_layer
        + hot_light * path_hot_layer;
    alpha_sum += path_haze_layer + path_core_layer + path_hot_layer;

    float path_filament_signal = 0.0;
    for (int wake_index = 0; wake_index < 4; wake_index++) {
        float fi = float(wake_index);
        float h1 = spark_hash(fi + 101.4);
        float h2 = spark_hash(fi + 111.8);
        float side = mod(fi, 2.0) < 0.5 ? -1.0 : 1.0;
        float path_curve = side * w * (0.018 + h1 * 0.020)
            + sin(path_t * (8.0 + h2 * 9.0) + elapsed * (8.0 + h1 * 8.0)
                + seed + fi * 1.9) * w * (0.019 + h2 * 0.018);
        float path_width = w * mix(0.012 + h2 * 0.004, 0.006, path_t);
        float path = exp(-pow(abs(path_q.y - path_curve)
            / max(path_width, 0.58), 1.30)) * path_window * trail_gate;
        float path_layer = path * filament_alpha * (0.075 + h1 * 0.035);
        vec3 path_color = mod(fi, 3.0) < 1.0 ? plasma_gold : plasma_cyan;
        color_sum += path_color * path_layer;
        alpha_sum += path_layer;
        path_filament_signal += path;
    }

    float spark_time = floor(elapsed * 11.0);
    float spark_sum = 0.0;
    for (int spark_index = 0; spark_index < 10; spark_index++) {
        float fi = float(spark_index);
        float h1 = spark_hash(fi + spark_time * 0.71 + 31.2);
        float h2 = spark_hash(fi + spark_time * 1.13 + 42.6);
        float h3 = spark_hash(fi + 53.9);
        vec2 spark_center = head + axis * w * mix(-0.76, 0.14, h1)
            + normal * w * (h2 - 0.5) * (0.18 + h1 * 0.12);
        vec2 spark_delta = local_position - spark_center;
        vec2 spark_q = vec2(dot(spark_delta, axis), dot(spark_delta, normal));
        float point = exp(-pow(length(vec2(spark_q.x / (w * 0.019),
            spark_q.y / (w * 0.026))), 1.48));
        float life = 0.42 + 0.58 * pow(max(sin(elapsed * (8.0 + h3 * 5.0)
            + fi * 2.3 + seed), 0.0), 4.0);
        spark_sum += point * life;
    }
    float spark_layer = spark_sum * filament_alpha * 0.38;
    color_sum += mix(cold_light, hot_light, 0.48) * spark_layer;
    alpha_sum += spark_layer;

    vec2 crawl_center = impact_center + axis * w * phase_progress * 0.12
        + normal * sin(phase_progress * 8.0 + seed) * w * 0.045;
    vec2 contact_delta = local_position - crawl_center;
    float contact_signal = 0.0;
    float contact_gold_signal = 0.0;
    float contact_cyan_signal = 0.0;
    for (int branch_index = 0; branch_index < 9; branch_index++) {
        float fi = float(branch_index);
        float h1 = spark_hash(fi + 67.4);
        float h2 = spark_hash(fi + 77.8);
        float h3 = spark_hash(fi + 87.2);
        float angle = h1 * 6.2831853 + sin(phase_progress * 5.0 + fi) * 0.16;
        vec2 branch_axis = axis * cos(angle) + normal * sin(angle);
        vec2 branch_normal = vec2(-branch_axis.y, branch_axis.x);
        float branch_x = dot(contact_delta, branch_axis);
        float branch_y = dot(contact_delta, branch_normal);
        float branch_length = w * (0.10 + h2 * 0.27 + critical * 0.025);
        float branch_curve = sin(branch_x / w * (14.0 + h1 * 12.0)
            + elapsed * (10.0 + h3 * 9.0) + fi) * w * (0.010 + h2 * 0.008);
        float branch_axial = soft_window(branch_x, 0.0, branch_length, w * 0.018);
        float branch_width = w * (0.008 + h3 * 0.006)
            * mix(1.0, 0.42, clamp(branch_x / max(branch_length, 1.0), 0.0, 1.0));
        float branch = exp(-pow(abs(branch_y - branch_curve)
            / max(branch_width, 0.52), 1.30)) * branch_axial;
        float branch_layer = branch * contact_strength * (0.27 + h1 * 0.13);
        vec3 branch_color = h2 < 0.44 ? plasma_gold : plasma_cyan;
        color_sum += branch_color * branch_layer;
        alpha_sum += branch_layer;
        contact_signal += branch;
        if (h2 < 0.44) {
            contact_gold_signal += branch;
        } else {
            contact_cyan_signal += branch;
        }
    }
    float contact_halo = exp(-pow(length(contact_delta)
        / (w * (0.065 + phase_progress * 0.17)), 1.30));
    float contact_layer = contact_halo * contact_strength * 0.19;
    color_sum += mix(plasma_cyan, plasma_gold, 0.38) * contact_layer;
    alpha_sum += contact_layer;

    float fizzle_gate = phase > 3.5 ? 1.0 : 0.0;
    float fizzle_radius = w * (0.07 + phase_progress * 0.24);
    float fizzle = exp(-pow(length(local_position - origin) / max(fizzle_radius, 1.0), 1.26));
    float fizzle_layer = fizzle * fizzle_gate * (1.0 - phase_progress) * 0.13;
    color_sum += plasma_cyan * fizzle_layer;
    alpha_sum += fizzle_layer;

    vec2 ground_delta = local_position - ground_center;
    vec2 ground_q = vec2(dot(ground_delta, axis), dot(ground_delta, normal));
    float ground = exp(-2.45 * (pow(ground_q.x / (w * 0.38), 2.0)
        + pow(ground_q.y / (w * 0.10), 2.0)));
    float ground_energy = body_alpha * 0.06 + filament_alpha * 0.025
        + contact_strength * 0.05;
    float ground_layer = ground * ground_energy;
    color_sum += deep_teal * ground_layer;
    alpha_sum += ground_layer;

    float edge_fade = smoothstep(0.0, 0.035, carrier_uv.x)
        * smoothstep(0.0, 0.035, carrier_uv.y)
        * smoothstep(0.0, 0.035, 1.0 - carrier_uv.x)
        * smoothstep(0.0, 0.035, 1.0 - carrier_uv.y);
    vec3 resolved_color = color_sum / max(alpha_sum, 0.001);
    resolved_color += hot_light * (white_core * body_alpha * 0.32
        + lead_point * body_alpha * 0.38 + path_hot * filament_alpha * 0.56
        + spark_sum * filament_alpha * 0.24
        + min(contact_gold_signal * contact_strength * 0.24, 0.52));
    resolved_color += cold_light * min(filament_signal * filament_alpha * 0.095
        + path_filament_signal * filament_alpha * 0.075
        + contact_cyan_signal * contact_strength * 0.19, 0.54);
    COLOR = vec4(resolved_color, clamp(alpha_sum * edge_fade, 0.0, 0.88));
}
