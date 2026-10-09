shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform float prominence : hint_range(0.0, 1.0) = 0.0;
uniform vec3 tint : source_color = vec3(0.98, 0.34, 0.04);

varying vec2 local_position;

void vertex() {
    local_position = VERTEX / max(1.0, tile_scale);
}

float ember_hash(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 37.17 + seed * 31.0);
    return fract(p.x * p.y);
}

float ember_noise(vec2 p) {
    vec2 cell = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(ember_hash(cell), ember_hash(cell + vec2(1.0, 0.0)), f.x),
        mix(ember_hash(cell + vec2(0.0, 1.0)), ember_hash(cell + vec2(1.0)), f.x), f.y);
}

float ember_fbm(vec2 p) {
    float value = ember_noise(p) * 0.56;
    value += ember_noise(p * 2.07 + vec2(4.3, -6.7)) * 0.28;
    value += ember_noise(p * 4.19 + vec2(-8.1, 3.5)) * 0.16;
    return value;
}

float segment_distance(vec2 p, vec2 a, vec2 b) {
    vec2 ab = b - a;
    float t = clamp(dot(p - a, ab) / max(dot(ab, ab), 0.0001), 0.0, 1.0);
    return length(p - (a + ab * t));
}

vec2 tail_point(vec2 head, vec2 velocity, float t, float loop_phase) {
    vec2 normal = vec2(-velocity.y, velocity.x);
    float curl = sin(t * 5.35 + loop_phase + t * t * 2.6);
    return head - velocity * (0.045 + t * 0.34)
        + normal * curl * (0.020 + t * 0.062);
}

float soft_ellipse(vec2 p, vec2 center, vec2 radius, float softness) {
    float d = length((p - center) / max(radius, vec2(0.001)));
    return 1.0 - smoothstep(1.0 - softness, 1.0 + softness, d);
}

void fragment() {
    vec2 p = local_position;
    float appear = smoothstep(0.015, 0.42, formation);
    float fade = 1.0 - smoothstep(0.24, 1.0, dissipation);
    float dive = smoothstep(0.0, 0.32, contact);
    float loop_phase = formation * 4.5238934
        + elapsed * (3.45 + seed * 1.15) + seed * 6.2831853;
    vec2 head = vec2((cos(loop_phase) * 0.15 + sin(loop_phase * 0.57) * 0.035)
            * (1.0 - dive),
        -0.36 + 0.085 * sin(loop_phase * 1.37) + 0.36 * dive);
    vec2 velocity = normalize(vec2(-sin(loop_phase), -0.72 * cos(loop_phase * 1.6))
        + vec2(0.001));
    vec2 q = p - head;
    float flow = ember_fbm(q * vec2(12.0, 9.0)
        + vec2(elapsed * 0.72, -elapsed * 1.14) + seed * 7.0);
    float sway = sin(elapsed * 5.2 + seed * 19.0) * 0.018 * (1.0 - dive);

    vec2 normal = vec2(-velocity.y, velocity.x);
    float body_scale = mix(0.78, 1.12, prominence);
    float belly = soft_ellipse(q, vec2(0.0, 0.015),
        vec2(0.086, 0.105) * body_scale, 0.23);
    float tall_tongue = soft_ellipse(q, -velocity * (0.072 + prominence * 0.034)
            + normal * sway,
        vec2(0.045, 0.128) * body_scale, 0.26);
    float curl_tongue = soft_ellipse(q, vec2(-0.054 - sway * 0.6, -0.070),
        vec2(0.048, 0.105), 0.27);
    float hook_tongue = soft_ellipse(q, vec2(0.054 + sway * 0.35, -0.048),
        vec2(0.040, 0.082), 0.28);
    float broken_edge = smoothstep(0.18, 0.72, flow);
    float outer_flame = max(max(belly, tall_tongue), max(curl_tongue, hook_tongue));
    outer_flame *= 0.70 + broken_edge * 0.30;
    float inner_flame = soft_ellipse(q, vec2(-sway * 0.20, -0.010),
        vec2(0.047, 0.073), 0.28);
    float white_core = soft_ellipse(q, vec2(0.0, 0.004), vec2(0.020, 0.034), 0.32);

    float tail = 0.0;
    float tail_rim = 0.0;
    for (int i = 0; i < 7; i++) {
        float t0 = float(i) / 7.0;
        float t1 = float(i + 1) / 7.0;
        vec2 a = tail_point(head, velocity, t0, loop_phase);
        vec2 b = tail_point(head, velocity, t1, loop_phase);
        float width = mix(0.032, 0.006, t1);
        float distance_to_tail = segment_distance(p, a, b);
        tail += 1.0 - smoothstep(width * 0.42, width, distance_to_tail);
        tail_rim += exp(-abs(distance_to_tail - width * 0.62)
            / max(width * 0.20, 0.001)) * (1.0 - t1);
    }
    tail = min(tail, 1.0) * (0.64 + 0.36 * flow);
    tail_rim = min(tail_rim, 1.0);

    vec2 smoke_a = tail_point(head, velocity, 0.62, loop_phase)
        + normal * (0.025 + 0.016 * sin(elapsed * 2.1 + seed * 23.0));
    vec2 smoke_b = tail_point(head, velocity, 0.86, loop_phase)
        - normal * (0.036 + 0.014 * cos(elapsed * 1.7 + seed * 29.0));
    float smoke = soft_ellipse(p, smoke_a, vec2(0.078, 0.054), 0.40) * 0.72
        + soft_ellipse(p, smoke_b, vec2(0.106, 0.067), 0.42) * 0.58;
    smoke *= (0.30 + ember_fbm(p * 9.0 + vec2(-elapsed * 0.22, elapsed * 0.14)) * 0.70)
        * (1.0 - dive * 0.72);

    float warm_halo = exp(-length(q * vec2(1.0, 0.82)) * 8.0)
        * (0.34 + 0.16 * sin(elapsed * 9.0 + seed * 13.0));
    vec2 ember_grid = q * 18.0 + vec2(-elapsed * 0.7, elapsed * 1.4);
    vec2 ember_cell = floor(ember_grid);
    vec2 ember_point = fract(ember_grid) - vec2(0.5);
    float ember_seed = ember_hash(ember_cell + vec2(seed * 17.0, 5.3));
    float loose_embers = smoothstep(0.94, 0.992, ember_seed)
        * (1.0 - smoothstep(0.035, 0.15, length(ember_point)))
        * (1.0 - smoothstep(0.10, 0.42, length(q))) * (1.0 - dive * 0.35);

    float burst = sin(clamp(contact / 0.28, 0.0, 1.0) * 3.14159265);
    float burst_ring = (1.0 - smoothstep(0.018, 0.060,
        abs(length(p * vec2(1.0, 1.48)) - (0.07 + contact * 0.34)))) * burst;
    float burst_glow = exp(-length(p * vec2(1.0, 1.20)) * 10.0) * burst;

    vec2 ground_q = vec2(p.x, (p.y - 0.055) * 3.25);
    float ground_noise = ember_fbm(ground_q * 13.0
        + vec2(elapsed * 0.13, -elapsed * 0.09));
    float ground_light = (1.0 - smoothstep(0.06, 0.42 + ground_noise * 0.05,
        length(ground_q))) * (0.28 + burst * 0.42);

    vec3 palette_tint = clamp(tint, vec3(0.76, 0.58, 0.45), vec3(1.24));
    vec3 soot = vec3(0.16, 0.012, 0.006) * palette_tint;
    vec3 smoke_red = vec3(0.31, 0.018, 0.009) * palette_tint;
    vec3 ember_red = vec3(1.05, 0.12, 0.015) * palette_tint;
    vec3 flame_orange = vec3(1.42, 0.48, 0.035) * palette_tint;
    vec3 flame_gold = vec3(1.52, 0.91, 0.16) * palette_tint;
    vec3 flame_white = vec3(1.60, 1.28, 0.52) * palette_tint;
    float dark_weight = tail * 0.30 + outer_flame * 0.14;
    float orange_weight = outer_flame * 0.72 + tail * 0.58 + loose_embers * 0.62;
    float gold_weight = inner_flame + tail_rim * 0.48 + burst_ring * 0.62;
    float light_weight = white_core + burst_glow * 0.58 + ground_light * 0.24;
    vec3 color = (mix(soot, ember_red, 0.58) * dark_weight + smoke_red * smoke * 0.62
        + flame_orange * orange_weight + flame_gold * gold_weight
        + flame_white * light_weight)
        / max(dark_weight + smoke * 0.62 + orange_weight + gold_weight + light_weight, 0.001);
    float alpha = outer_flame * 0.72 + inner_flame * 0.62 + white_core * 0.54
        + tail * 0.55 + tail_rim * 0.30 + smoke * 0.24 + warm_halo * 0.18
        + loose_embers * 0.48 + burst_ring * 0.46 + burst_glow * 0.20
        + ground_light * 0.14;
    vec2 edge = smoothstep(vec2(0.0), vec2(0.045), UV)
        * smoothstep(vec2(0.0), vec2(0.045), vec2(1.0) - UV);
    float role_alpha = mix(0.74, 1.0, prominence);
    COLOR = vec4(color, min(alpha * appear * fade * role_alpha, 0.94)
        * edge.x * edge.y * COLOR.a);
}
