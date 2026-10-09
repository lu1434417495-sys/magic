shader_type canvas_item;
render_mode unshaded, blend_mix;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_width = 96.0;
uniform vec3 tint : source_color = vec3(0.26, 0.82, 1.0);
uniform vec2 direction = vec2(1.0, 0.0);
uniform vec2 origin = vec2(0.0);
uniform vec2 aim = vec2(0.0);
uniform vec2 endpoint = vec2(0.0);
uniform vec2 source_ground = vec2(0.0);
uniform vec2 target_ground = vec2(0.0);
uniform vec2 endpoint_ground = vec2(0.0);
uniform vec2 visual_center = vec2(0.0);
uniform vec2 ground_center = vec2(0.0);
uniform vec2 impact_center = vec2(0.0);
uniform float body_length = 96.0;
uniform float body_width = 8.0;
uniform float body_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float mist_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float impact_strength : hint_range(0.0, 1.0) = 0.0;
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

float frost_hash(vec2 p) {
    p = fract(p * vec2(123.34, 345.45));
    p += dot(p, p + 34.345 + seed * 0.017);
    return fract(p.x * p.y);
}

float frost_hash11(float value) {
    return fract(sin(value * 93.173 + seed * 0.117) * 43758.5453);
}

float frost_noise(vec2 p) {
    vec2 cell = floor(p);
    vec2 f = fract(p);
    vec2 blend = f * f * (3.0 - 2.0 * f);
    float a = frost_hash(cell);
    float b = frost_hash(cell + vec2(1.0, 0.0));
    float c = frost_hash(cell + vec2(0.0, 1.0));
    float d = frost_hash(cell + vec2(1.0, 1.0));
    return mix(mix(a, b, blend.x), mix(c, d, blend.x), blend.y);
}

float frost_fbm(vec2 p) {
    float sum = 0.0;
    float weight = 0.55;
    for (int octave = 0; octave < 4; octave++) {
        sum += frost_noise(p) * weight;
        p = p * 2.03 + vec2(7.7, 3.1);
        weight *= 0.48;
    }
    return sum;
}

float soft_window(float value, float low, float high, float feather) {
    return smoothstep(low - feather, low + feather, value)
        * (1.0 - smoothstep(high - feather, high + feather, value));
}

void fragment() {
    float w = max(tile_width, 1.0);
    vec2 axis = normalize(direction + vec2(0.0001, 0.0001));
    vec2 normal = vec2(-axis.y, axis.x);
    vec2 delta = local_position - visual_center;
    vec2 q = vec2(dot(delta, axis), dot(delta, normal));
    float half_length = max(body_length * 0.5, 1.0);
    float axial = soft_window(q.x, -half_length, half_length, w * 0.045);
    float along = clamp((q.x + half_length) / max(body_length, 1.0), 0.0, 1.0);
    float spindle = pow(max(sin(along * 3.14159265), 0.0), 0.48);
    spindle *= mix(0.76, 1.0, along);
    float local_width = max(body_width * (0.12 + spindle * 0.88), 0.9);

    float phase_speed = phase < 0.5 ? 0.55 : 2.8;
    float grain = frost_fbm(vec2(q.x / (w * 0.19) - elapsed * phase_speed,
        q.y / (w * 0.095) + seed * 0.011));
    float slow_grain = frost_fbm(vec2(q.x / (w * 0.36) + seed * 0.007,
        q.y / (w * 0.21) - elapsed * 0.25));
    float cross = abs(q.y) / local_width;
    float volume = exp(-pow(cross, 1.72)) * axial;
    float rim = exp(-pow(abs(cross - 0.72) / 0.34, 1.46)) * axial;
    float inner = exp(-pow(abs(q.y + local_width * 0.05)
        / max(local_width * 0.56, 0.75), 1.54)) * axial;
    volume *= mix(0.82, 1.12, grain);

    float glide = fract(elapsed * 0.74 + seed * 0.019);
    float glide_band = exp(-pow((along - glide) / 0.115, 2.0));
    float highlight_width = max(local_width * mix(0.105, 0.15, slow_grain), 0.58);
    float upper_reflection = exp(-pow(abs(q.y + local_width * (0.38 + grain * 0.05))
        / highlight_width, 1.48)) * axial;
    float highlight = upper_reflection * (0.72 + glide_band * 0.90);
    float scatter = exp(-pow(abs(q.y) / max(local_width * 2.65, 1.0), 1.24)) * axial;

    float crack_sum = 0.0;
    for (int crack_index = 0; crack_index < 3; crack_index++) {
        float fi = float(crack_index);
        float h1 = frost_hash11(fi + 3.1);
        float h2 = frost_hash11(fi + 13.7);
        float crack_y = (h1 - 0.5) * local_width * 0.82
            + sin(along * (10.0 + h2 * 8.0) + fi * 1.8 + seed) * local_width * 0.13;
        float crack = exp(-pow(abs(q.y - crack_y) / max(w * (0.008 + h2 * 0.003), 0.62), 1.30));
        float broken = 0.34 + 0.66 * pow(0.5 + 0.5
            * sin(along * (24.0 + h1 * 16.0) + fi * 4.1), 4.0);
        crack_sum += crack * axial * volume * broken;
    }

    float filament_sum = 0.0;
    for (int strand_index = 0; strand_index < 3; strand_index++) {
        float fi = float(strand_index);
        float h1 = frost_hash11(fi + 21.3);
        float h2 = frost_hash11(fi + 31.9);
        float side = mod(fi, 2.0) < 0.5 ? -1.0 : 1.0;
        float strand_y = side * local_width * (1.18 + h1 * 0.70)
            + sin(along * (8.0 + h2 * 5.0) - elapsed * (2.8 + h1 * 1.8)
                + fi * 1.37) * local_width * (0.46 + h2 * 0.32);
        float strand = exp(-pow(abs(q.y - strand_y)
            / max(w * (0.010 + h2 * 0.004), 0.72), 1.32));
        float strand_axial = soft_window(q.x, -half_length * (1.0 + h1 * 0.25),
            half_length * (0.62 + h2 * 0.30), w * 0.075);
        filament_sum += strand * strand_axial * (0.62 + 0.38
            * sin(along * 13.0 + elapsed * 3.2 + fi));
    }

    float sparkle_sum = 0.0;
    for (int sparkle_index = 0; sparkle_index < 8; sparkle_index++) {
        float fi = float(sparkle_index);
        float h1 = frost_hash11(fi + 42.7);
        float h2 = frost_hash11(fi + 52.4);
        vec2 sparkle_center = vec2(mix(-half_length * 1.22, half_length * 0.92, h1),
            (h2 - 0.5) * body_width * 3.6);
        vec2 sparkle_delta = q - sparkle_center;
        float diamond_distance = abs(sparkle_delta.x) / (w * 0.022)
            + abs(sparkle_delta.y) / (w * 0.040);
        float blink = pow(max(0.0, sin(elapsed * (5.0 + h2 * 4.0)
            + fi * 2.7 + seed)), 6.0);
        sparkle_sum += exp(-pow(diamond_distance, 1.45)) * (0.28 + blink * 0.96);
    }

    float wake_distance = clamp((-q.x - half_length) / (w * 1.55), 0.0, 1.0);
    float wake_near = 1.0 - smoothstep(-half_length - w * 0.06,
        -half_length + w * 0.25, q.x);
    float wake_far = smoothstep(-half_length - w * 1.58,
        -half_length - w * 0.82, q.x);
    float wake_window = wake_near * wake_far;
    float wake_wobble = sin(wake_distance * 8.2 + elapsed * 1.8 + seed) * w * 0.030;
    float wake_width = w * mix(0.085, 0.30, wake_distance);
    float wake_noise = frost_fbm(vec2((-q.x) / (w * 0.20) - elapsed * 1.45,
        (q.y + wake_wobble) / (w * 0.13) + seed * 0.019));
    float wake = exp(-pow(abs(q.y + wake_wobble) / wake_width, 1.22));
    wake *= wake_window * mix(0.22, 1.0, wake_noise) * mist_alpha;
    float powder_noise = frost_noise(vec2((-q.x) / (w * 0.048) - elapsed * 2.4,
        q.y / (w * 0.052) + seed * 0.031));
    float powder = wake * pow(powder_noise, 7.0);

    vec2 impact_delta = local_position - impact_center;
    vec2 impact_q = vec2(dot(impact_delta, axis), dot(impact_delta, normal));
    float tip_flash = exp(-pow(length(impact_delta) / (w * (0.055 + critical * 0.015)), 1.55));
    tip_flash *= impact_strength;
    float fracture_sum = 0.0;
    for (int ray_index = 0; ray_index < 7; ray_index++) {
        float fi = float(ray_index);
        float h1 = frost_hash11(fi + 63.2);
        float h2 = frost_hash11(fi + 73.8);
        float ray_angle = (fi - 3.0) * 0.23 + (h1 - 0.5) * 0.18;
        if (ray_index > 4) {
            ray_angle += ray_index == 5 ? 2.48 : -2.52;
        }
        vec2 ray_axis = axis * cos(ray_angle) + normal * sin(ray_angle);
        vec2 ray_normal = vec2(-ray_axis.y, ray_axis.x);
        float ray_x = dot(impact_delta, ray_axis);
        float ray_y = dot(impact_delta, ray_normal);
        float ray_length = w * (0.17 + h2 * 0.34 + critical * 0.045);
        float ray_curve = sin(ray_x / w * (15.0 + h1 * 8.0) + fi) * w * 0.012;
        float ray_axial = soft_window(ray_x, 0.0, ray_length, w * 0.022);
        float ray_width = w * mix(0.010, 0.004, clamp(ray_x / max(ray_length, 1.0), 0.0, 1.0));
        fracture_sum += exp(-pow(abs(ray_y - ray_curve) / max(ray_width, 0.35), 1.28))
            * ray_axial;
    }
    fracture_sum *= impact_strength;

    vec2 fall_center = impact_center + vec2(0.0, w * (0.04 + phase_progress * 0.25));
    vec2 fall_delta = local_position - fall_center;
    vec2 fall_q = vec2(dot(fall_delta, axis), dot(fall_delta, normal)) / w;
    float fall_noise = frost_fbm(fall_q * 6.4 + vec2(seed * 0.014, -elapsed * 0.42));
    float fall_mist = exp(-pow(length(vec2(fall_q.x * 0.82, fall_q.y * 1.20))
        / (0.13 + phase_progress * 0.28), 1.28));
    float is_impact = phase > 1.5 && phase < 2.5 ? 1.0 : 0.0;
    fall_mist *= mix(0.24, 1.0, fall_noise) * mist_alpha * is_impact;

    float is_charge = phase < 0.5 ? 1.0 : 0.0;
    float is_fizzle = phase > 3.5 ? 1.0 : 0.0;
    vec2 origin_delta = local_position - origin;
    vec2 origin_q = vec2(dot(origin_delta, axis), dot(origin_delta, normal)) / w;
    float condense_radius = mix(0.35, 0.13, phase_progress);
    float condense_noise = frost_fbm(origin_q * 7.0
        + vec2(elapsed * 0.28, seed * 0.021));
    float condense = exp(-pow(length(origin_q) / max(condense_radius, 0.05), 1.28));
    condense *= mix(0.28, 1.0, condense_noise) * is_charge * phase_progress;
    float dissolve_radius = 0.10 + phase_progress * 0.30;
    float dissolve = exp(-pow(length(origin_q) / dissolve_radius, 1.24));
    dissolve *= mix(0.24, 1.0, condense_noise) * is_fizzle * (1.0 - phase_progress);

    vec2 ground_delta = local_position - ground_center;
    vec2 ground_q = vec2(dot(ground_delta, axis), dot(ground_delta, normal));
    float ground_field = exp(-2.35 * (pow(ground_q.x / (w * 0.58), 2.0)
        + pow(ground_q.y / (w * 0.13), 2.0)));
    float ground_energy = body_alpha * 0.30 + mist_alpha * 0.15 + impact_strength * 0.18;

    vec3 deep_ice = mix(vec3(0.018, 0.19, 0.39), tint * vec3(0.07, 0.36, 0.64), 0.10);
    vec3 clear_ice = mix(vec3(0.045, 0.50, 0.82), tint * vec3(0.11, 0.59, 0.86), 0.10);
    vec3 inner_ice = vec3(0.15, 0.70, 0.94);
    vec3 frost_light = mix(vec3(0.70, 0.96, 1.0), vec3(0.45, 0.76, 1.0), shielded * 0.65);
    vec3 mist_color = vec3(0.075, 0.39, 0.61);
    vec3 color_sum = vec3(0.0);
    float alpha_sum = 0.0;

    float lower_depth = volume * smoothstep(-0.18, 0.74, q.y / max(local_width, 0.8));
    float rim_layer = rim * body_alpha * 0.27;
    float volume_layer = volume * body_alpha * 0.31;
    float inner_layer = inner * body_alpha * 0.24;
    float lower_layer = lower_depth * body_alpha * 0.23;
    float crack_layer = crack_sum * body_alpha * 0.19;
    float highlight_layer = highlight * body_alpha * 0.44;
    float scatter_layer = scatter * body_alpha * 0.040;
    float filament_layer = filament_sum * body_alpha * 0.19;
    float sparkle_layer = sparkle_sum * (body_alpha * 0.31 + mist_alpha * 0.07);
    float wake_layer = wake * 0.11;
    float powder_layer = powder * 0.18;
    float flash_layer = tip_flash * (0.34 + critical * 0.08);
    float fracture_layer = fracture_sum * (0.12 + critical * 0.025);
    float fall_layer = fall_mist * 0.16;
    float condense_layer = condense * 0.15;
    float dissolve_layer = dissolve * 0.13;
    float ground_layer = ground_field * ground_energy * 0.080;

    color_sum += deep_ice * rim_layer;
    color_sum += clear_ice * volume_layer;
    color_sum += inner_ice * inner_layer;
    color_sum += deep_ice * lower_layer;
    color_sum += frost_light * crack_layer;
    color_sum += frost_light * highlight_layer;
    color_sum += clear_ice * scatter_layer;
    color_sum += mix(clear_ice, frost_light, 0.55) * filament_layer;
    color_sum += frost_light * sparkle_layer;
    color_sum += mist_color * wake_layer;
    color_sum += mix(clear_ice, frost_light, 0.36) * powder_layer;
    color_sum += frost_light * flash_layer;
    color_sum += mix(clear_ice, frost_light, 0.42) * fracture_layer;
    color_sum += mist_color * fall_layer;
    color_sum += mist_color * (condense_layer + dissolve_layer);
    color_sum += deep_ice * ground_layer;
    alpha_sum = rim_layer + volume_layer + inner_layer + lower_layer + crack_layer + highlight_layer
        + scatter_layer + filament_layer + sparkle_layer + wake_layer + powder_layer
        + flash_layer + fracture_layer + fall_layer + condense_layer + dissolve_layer
        + ground_layer;

    float edge_fade = smoothstep(0.0, 0.035, carrier_uv.x)
        * smoothstep(0.0, 0.035, carrier_uv.y)
        * smoothstep(0.0, 0.035, 1.0 - carrier_uv.x)
        * smoothstep(0.0, 0.035, 1.0 - carrier_uv.y);
    vec3 resolved_color = color_sum / max(alpha_sum, 0.001);
    resolved_color += frost_light * (upper_reflection * body_alpha * 0.46
        + glide_band * upper_reflection * body_alpha * 0.34 + tip_flash * 0.42);
    COLOR = vec4(resolved_color, clamp(alpha_sum * edge_fade, 0.0, 0.88));
}
