shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec2 origin = vec2(0.0);
uniform vec2 contact_center = vec2(1.0, 0.0);
uniform vec2 contact_ground = vec2(1.0, 0.0);
uniform vec2 direction = vec2(1.0, 0.0);
uniform float tile_width = 96.0;
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(1.0);
uniform float released = 1.0;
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
    p = fract(p * vec2(127.71, 311.93));
    p += dot(p, p + 37.17 + seed * 0.019);
    return fract(p.x * p.y);
}

float value_noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
        mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0)), f.x), f.y);
}

float curse_fbm(vec2 p) {
    float sum = value_noise(p) * 0.55;
    sum += value_noise(p * 2.07 + vec2(6.7, -3.9)) * 0.28;
    sum += value_noise(p * 4.23 + vec2(-5.1, 9.8)) * 0.17;
    return sum;
}

void fragment() {
    float w = max(tile_width, 1.0);
    float p = clamp(phase_progress, 0.0, 1.0);
    float charge_gate = 1.0 - step(0.5, phase);
    float flight_gate = step(0.5, phase) * (1.0 - step(1.5, phase));
    float impact_gate = step(1.5, phase) * (1.0 - step(2.5, phase));
    float miss_gate = step(2.5, phase) * (1.0 - step(3.5, phase));
    float fizzle_gate = step(3.5, phase);

    vec2 cast_axis = length(direction) > 0.001 ? normalize(direction) : vec2(1.0, 0.0);
    vec2 cast_tangent = vec2(-cast_axis.y, cast_axis.x);
    vec2 rise_vector = contact_center - contact_ground;
    float body_height = max(length(rise_vector), w * 0.36);
    vec2 rise_axis = length(rise_vector) > w * 0.08
        ? normalize(rise_vector) : vec2(0.0, -1.0);
    vec2 coil_tangent = vec2(-rise_axis.y, rise_axis.x);
    vec2 contact_delta = local_position - contact_ground;
    float height = dot(contact_delta, rise_axis) / body_height;
    float lateral = dot(contact_delta, coil_tangent) / w;
    float coil_noise = curse_fbm(vec2(lateral * 7.0 + seed * 0.007,
        height * 6.0 - elapsed * 0.31));

    // A low irregular smoke pool arms at the frozen contact point. An
    // unreleased cast never reveals a target-side effect.
    vec2 pool_p = (local_position - contact_ground) / w;
    float pool_noise = curse_fbm(pool_p * vec2(5.2, 13.0)
        + vec2(elapsed * 0.13, -elapsed * 0.08));
    float pool_distance = length(vec2(pool_p.x * 0.82, pool_p.y * 3.6));
    float pool_shape = 1.0 - smoothstep(0.08,
        0.43 + pool_noise * 0.09, pool_distance);
    float charge_pool = pool_shape * (0.26 + pool_noise * 0.60)
        * smoothstep(0.02, 0.56, p) * charge_gate * released * 0.82;
    float pool_hold = pool_shape * (0.26 + pool_noise * 0.54)
        * (flight_gate * (0.62 + p * 0.18)
            + impact_gate * (0.48 - p * 0.30)
            + miss_gate * (0.34 - p * 0.26));
    float low_wisp_center = sin(height * 13.0 - elapsed * 1.1 + seed * 0.03) * 0.10;
    float low_wisp = (1.0 - smoothstep(0.018, 0.090,
        abs(lateral - low_wisp_center)))
        * smoothstep(-0.04, 0.02, height)
        * (1.0 - smoothstep(0.16, 0.32, height))
        * charge_gate * released * smoothstep(0.10, 0.66, p) * 0.58;

    // Three staggered vines rise around the contact column. There is no
    // origin-to-contact interpolation in this phase.
    float reach_a = 1.48 * smoothstep(0.00, 0.70, p);
    float reach_b = 1.42 * smoothstep(0.10, 0.84, p);
    float reach_c = 1.52 * smoothstep(0.20, 0.96, p);
    float center_a = sin(height * 10.4 - elapsed * 0.88 + seed * 0.021) * (0.31 - height * 0.060);
    float center_b = sin(height * 7.7 + elapsed * 0.72 + 2.1 + seed * 0.013) * (0.38 - height * 0.076);
    float center_c = sin(height * 13.8 - elapsed * 0.53 + 4.3) * (0.25 - height * 0.045);
    float window_a = smoothstep(-0.04, 0.025, height)
        * (1.0 - smoothstep(reach_a - 0.06, reach_a + 0.06, height));
    float window_b = smoothstep(-0.05, 0.020, height)
        * (1.0 - smoothstep(reach_b - 0.06, reach_b + 0.06, height));
    float window_c = smoothstep(-0.03, 0.030, height)
        * (1.0 - smoothstep(reach_c - 0.05, reach_c + 0.05, height));
    float vine_a = (1.0 - smoothstep(0.018, 0.092,
        abs(lateral - center_a) + (coil_noise - 0.5) * 0.025)) * window_a;
    float vine_b = (1.0 - smoothstep(0.020, 0.108,
        abs(lateral - center_b) + (coil_noise - 0.5) * 0.030)) * window_b;
    float vine_c = (1.0 - smoothstep(0.012, 0.068,
        abs(lateral - center_c) + (coil_noise - 0.5) * 0.018)) * window_c;
    float flight_vines = (vine_a * 0.88 + vine_b * 0.72 + vine_c * 0.60)
        * (0.56 + coil_noise * 0.44) * flight_gate;
    float flight_cores = ((1.0 - smoothstep(0.006, 0.024, abs(lateral - center_a))) * window_a * 0.68
        + (1.0 - smoothstep(0.007, 0.029, abs(lateral - center_b))) * window_b * 0.48
        + (1.0 - smoothstep(0.005, 0.020, abs(lateral - center_c))) * window_c * 0.42)
        * flight_gate;

    // Only committed contact tightens and infects the torso.
    float cinch = 1.0 - smoothstep(0.0, 0.72, p) * 0.58;
    float contact_window = smoothstep(-0.05, 0.02, height)
        * (1.0 - smoothstep(1.43, 1.56, height));
    float contact_a = 1.0 - smoothstep(0.015, 0.083,
        abs(lateral - center_a * cinch));
    float contact_b = 1.0 - smoothstep(0.018, 0.098,
        abs(lateral - center_b * cinch));
    float contact_c = 1.0 - smoothstep(0.010, 0.064,
        abs(lateral - center_c * cinch));
    float contact_fade = 1.0 - smoothstep(0.62, 1.0, p);
    float contact_vines = (contact_a * 0.84 + contact_b * 0.68 + contact_c * 0.54)
        * contact_window * (0.56 + coil_noise * 0.44)
        * impact_gate * contact_fade;
    vec2 body_p = (local_position - contact_center) / w;
    float body_noise = curse_fbm(body_p * vec2(5.1, 3.8)
        + vec2(elapsed * 0.15, -elapsed * 0.10));
    float body_distance = length(vec2(body_p.x * 2.55, body_p.y * 1.42));
    float body_cloud = (1.0 - smoothstep(0.13,
        0.33 + body_noise * 0.055, body_distance))
        * (0.40 + body_noise * 0.60);
    float contact_truth = hit * (1.0 - blocked);
    float infection = body_cloud * impact_gate * contact_truth
        * smoothstep(0.05, 0.26, p) * contact_fade;

    // Barrier and miss branches stay on their frozen endpoint anchors.
    vec2 blocked_p = (local_position - contact_center) / w;
    float blocked_noise = curse_fbm(blocked_p * 6.2
        + vec2(-elapsed * 0.22, elapsed * 0.16));
    float blocked_cloud = (1.0 - smoothstep(0.07, 0.32 + blocked_noise * 0.09,
        length(vec2(dot(blocked_p, cast_axis) * 1.65,
            dot(blocked_p, cast_tangent) * 0.78))))
        * (1.0 - smoothstep(0.015, 0.27, dot(blocked_p, cast_axis)))
        * impact_gate * blocked * contact_fade;
    float droop_height = height + p * (0.34 + abs(lateral) * 0.18);
    float miss_window = smoothstep(-0.08, 0.01, droop_height)
        * (1.0 - smoothstep(1.28, 1.50, droop_height));
    float miss_center = sin(droop_height * 9.6 + elapsed * 0.46 + seed * 0.017)
        * (0.18 + p * 0.06);
    float miss_vines = (1.0 - smoothstep(0.025, 0.125,
        abs(lateral - miss_center))) * miss_window
        * (0.42 + coil_noise * 0.58) * miss_gate * (1.0 - p);

    // Fizzle remains source-only.
    vec2 source_p = (local_position - origin) / w;
    float source_noise = curse_fbm(source_p * 5.7
        + vec2(elapsed * 0.22, -elapsed * 0.31));
    float source_radius = length(source_p);
    float source_angle = atan(source_p.y, source_p.x);
    float source_swirl = 0.5 + 0.5 * sin(source_angle * 4.0
        + source_radius * 20.0 - elapsed * 2.2 + source_noise * 3.0);
    float source_cloud = 1.0 - smoothstep(0.06 + p * 0.02,
        0.25 - p * 0.09, source_radius);
    float source_charge = source_cloud * (0.22 + source_swirl * 0.32 + source_noise * 0.40)
        * smoothstep(0.0, 0.20, p) * charge_gate * 0.42;
    float fizzle_radius = 0.12 + p * 0.19;
    float fizzle_cloud = 1.0 - smoothstep(fizzle_radius * 0.44,
        fizzle_radius * (0.88 + source_noise * 0.17), source_radius);
    float fizzle = fizzle_cloud * (0.30 + source_noise * 0.70)
        * fizzle_gate * (1.0 - p) * (1.0 - released);

    vec3 neutral_tint = clamp(tint, vec3(0.72), vec3(1.18));
    vec3 dried_plum = vec3(0.070, 0.012, 0.090) * neutral_tint;
    vec3 curse_violet = vec3(0.41, 0.035, 0.47) * neutral_tint;
    vec3 orchid = vec3(0.76, 0.15, 0.66) * neutral_tint;
    vec3 tarnished_gold = vec3(0.66, 0.39, 0.12) * neutral_tint;
    vec3 shield_blue = vec3(0.42, 0.64, 0.91);
    float density = source_charge + charge_pool + low_wisp + pool_hold
        + flight_vines + flight_cores * 0.30 + contact_vines
        + infection + blocked_cloud + miss_vines + fizzle;
    vec3 color = mix(dried_plum, curse_violet, clamp(density * 0.84, 0.0, 1.0));
    float front_light = smoothstep(-0.04, 0.18,
        lateral - (center_a + center_c) * 0.22);
    color += orchid * (flight_vines * (0.22 + front_light * 0.24)
        + contact_vines * (0.18 + front_light * 0.22)
        + infection * (0.08 + critical * 0.07) + low_wisp * 0.20);
    color += tarnished_gold * (flight_cores * 0.18 + infection * 0.045);
    color = mix(color, shield_blue,
        clamp(blocked * blocked_cloud * 0.24 + shielded * infection * 0.18,
            0.0, 0.31));
    float alpha = source_charge * 0.42 + charge_pool * 0.66 + low_wisp * 0.70
        + pool_hold * 0.48 + flight_vines * 0.90 + flight_cores * 0.58
        + contact_vines * 0.92 + infection * 0.30 + blocked_cloud * 0.52
        + miss_vines * 0.48 + fizzle * 0.38;
    vec2 carrier_edge = smoothstep(vec2(0.0), vec2(0.042), local_uv)
        * smoothstep(vec2(0.0), vec2(0.042), vec2(1.0) - local_uv);
    COLOR = vec4(color, min(alpha, 0.72) * carrier_edge.x * carrier_edge.y * COLOR.a);
}
