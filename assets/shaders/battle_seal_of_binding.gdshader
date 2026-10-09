shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float flight_progress : hint_range(0.0, 1.0) = 0.0;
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

float seal_hash(vec2 p) {
    p = fract(p * vec2(127.17, 311.73));
    p += dot(p, p.yx + 31.19 + seed * 0.013);
    return fract(p.x * p.y);
}

float seal_noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(seal_hash(i), seal_hash(i + vec2(1.0, 0.0)), f.x),
        mix(seal_hash(i + vec2(0.0, 1.0)), seal_hash(i + vec2(1.0)), f.x), f.y);
}

vec2 rotate_seal(vec2 p, float angle) {
    float c = cos(angle);
    float s = sin(angle);
    return vec2(c * p.x - s * p.y, s * p.x + c * p.y);
}

float segment_distance(vec2 p, vec2 a, vec2 b) {
    vec2 d = b - a;
    return length(p - a - d * clamp(dot(p - a, d) / max(dot(d, d), 0.00001), 0.0, 1.0));
}

float tapered_brush(vec2 p, vec2 a, vec2 b, float width_a, float width_b,
        float reveal, float order, float duration, float roughness) {
    vec2 delta = b - a;
    float along = clamp(dot(p - a, delta) / max(dot(delta, delta), 0.00001), 0.0, 1.0);
    float local_reveal = clamp((reveal - order) / max(duration, 0.001), 0.0, 1.0);
    float written = 1.0 - smoothstep(local_reveal - 0.075, local_reveal + 0.018, along);
    float width = mix(width_a, width_b, smoothstep(0.0, 1.0, along));
    float grain = seal_noise(vec2(along * 37.0 + order * 29.0,
        dot(p, vec2(13.0, -9.0)) + seed * 0.007));
    width *= mix(0.86, 1.14, grain * roughness + (1.0 - roughness) * 0.5);
    float distance_to_stroke = segment_distance(p, a, b);
    float core = 1.0 - smoothstep(width * 0.54, width, distance_to_stroke);
    float bristle = 0.76 + 0.24 * seal_noise(p * 43.0 + vec2(order * 17.0, seed * 0.011));
    return core * written * bristle;
}

float binding_script(vec2 p, float reveal, float width_scale) {
    float glyph = 0.0;
    glyph += tapered_brush(p, vec2(-0.34, -0.30), vec2(-0.22, -0.43), 0.020 * width_scale, 0.046 * width_scale, reveal, 0.00, 0.08, 0.9);
    glyph += tapered_brush(p, vec2(-0.22, -0.43), vec2(0.00, -0.48), 0.046 * width_scale, 0.034 * width_scale, reveal, 0.07, 0.09, 0.9);
    glyph += tapered_brush(p, vec2(0.00, -0.48), vec2(0.25, -0.40), 0.034 * width_scale, 0.016 * width_scale, reveal, 0.15, 0.09, 0.9);
    glyph += tapered_brush(p, vec2(0.25, -0.40), vec2(0.34, -0.24), 0.016 * width_scale, 0.006 * width_scale, reveal, 0.23, 0.07, 0.9);
    glyph += tapered_brush(p, vec2(0.08, -0.39), vec2(0.01, -0.16), 0.054 * width_scale, 0.043 * width_scale, reveal, 0.30, 0.10, 0.9);
    glyph += tapered_brush(p, vec2(0.01, -0.16), vec2(0.02, 0.12), 0.043 * width_scale, 0.032 * width_scale, reveal, 0.39, 0.11, 0.9);
    glyph += tapered_brush(p, vec2(0.02, 0.12), vec2(0.12, 0.34), 0.032 * width_scale, 0.018 * width_scale, reveal, 0.49, 0.09, 0.9);
    glyph += tapered_brush(p, vec2(0.12, 0.34), vec2(0.33, 0.41), 0.018 * width_scale, 0.004 * width_scale, reveal, 0.57, 0.07, 0.9);
    glyph += tapered_brush(p, vec2(-0.24, -0.16), vec2(-0.37, 0.00), 0.040 * width_scale, 0.028 * width_scale, reveal, 0.63, 0.08, 0.9);
    glyph += tapered_brush(p, vec2(-0.37, 0.00), vec2(-0.28, 0.21), 0.028 * width_scale, 0.018 * width_scale, reveal, 0.70, 0.08, 0.9);
    glyph += tapered_brush(p, vec2(-0.28, 0.21), vec2(-0.08, 0.27), 0.018 * width_scale, 0.005 * width_scale, reveal, 0.77, 0.07, 0.9);
    glyph += tapered_brush(p, vec2(0.22, -0.14), vec2(0.36, 0.01), 0.034 * width_scale, 0.021 * width_scale, reveal, 0.83, 0.07, 0.9);
    glyph += tapered_brush(p, vec2(0.36, 0.01), vec2(0.22, 0.19), 0.021 * width_scale, 0.010 * width_scale, reveal, 0.89, 0.07, 0.9);
    glyph += tapered_brush(p, vec2(0.22, 0.19), vec2(0.03, 0.13), 0.010 * width_scale, 0.003 * width_scale, reveal, 0.95, 0.05, 0.9);
    return clamp(glyph, 0.0, 1.0);
}

float soft_paper(vec2 p, vec2 half_size, float noise_value) {
    vec2 d = abs(p) - half_size;
    float outside = length(max(d, vec2(0.0)));
    float inside = min(max(d.x, d.y), 0.0);
    float sdf = outside + inside - 0.045 + (noise_value - 0.5) * 0.026;
    return 1.0 - smoothstep(-0.010, 0.035, sdf);
}

float charm_strip(vec2 p, vec2 at, float angle, float scale) {
    vec2 q = rotate_seal((p - at) / scale, angle);
    float grain = seal_noise(q * 10.0 + vec2(seed * 0.01, 4.0));
    float body = soft_paper(q, vec2(0.13, 0.30), grain);
    float slit = 1.0 - smoothstep(0.014, 0.045, abs(q.x + 0.035 * sin(q.y * 13.0)));
    slit *= smoothstep(-0.22, -0.08, q.y) * (1.0 - smoothstep(0.08, 0.24, q.y));
    return body * (0.32 + slit * 0.68);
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
    vec2 tangent = vec2(-axis.y, axis.x);
    vec2 source_q = (world_position - origin) / w;
    float source_r = length(source_q);
    float source_angle = atan(source_q.y, source_q.x);
    float source_ink = (1.0 - smoothstep(0.018, 0.072,
        abs(source_r - (0.16 + 0.035 * sin(source_angle * 3.0 + elapsed * 2.2)))))
        * charge_gate * smoothstep(0.05, 0.76, p);
    float source_bloom = exp(-source_r * 18.0) * charge_gate * smoothstep(0.18, 0.88, p);
    float fizzle_noise = seal_noise(source_q * 9.0 + vec2(elapsed * 0.22, -elapsed * 0.31));
    float fizzle = (1.0 - smoothstep(0.04, 0.35 + p * 0.12, source_r))
        * (0.20 + fizzle_noise * 0.80) * fizzle_gate * (1.0 - p);

    vec2 route = endpoint - origin;
    float route_length = max(length(route), 0.001);
    vec2 route_axis = route / route_length;
    vec2 route_normal = vec2(-route_axis.y, route_axis.x);
    vec2 route_delta = world_position - origin;
    float route_along = dot(route_delta, route_axis) / route_length;
    float route_cross = dot(route_delta, route_normal) / w;
    float head = clamp(flight_progress, 0.0, 1.0);
    float traveling_ink = exp(-abs(route_cross + sin(route_along * 11.0 + seed) * 0.020) * 28.0)
        * smoothstep(head - 0.26, head - 0.05, route_along)
        * (1.0 - smoothstep(head - 0.01, head + 0.035, route_along)) * flight_gate;
    float brush_head = exp(-length(vec2((route_along - head) * route_length / w, route_cross)) * 23.0)
        * flight_gate;

    vec2 raw_q = (world_position - endpoint) / w;
    vec2 q = vec2(dot(raw_q, axis), dot(raw_q, tangent));
    q = rotate_seal(q, -0.08 + 0.035 * sin(seed * 0.03));
    float arrival = flight_gate * smoothstep(0.06, 0.76, flight_progress)
        + impact_gate + miss_gate;
    float reveal = flight_gate * smoothstep(0.02, 0.95, flight_progress)
        + impact_gate + miss_gate * 0.80;
    float fade = flight_gate + impact_gate * (1.0 - smoothstep(0.66, 1.0, p))
        + miss_gate * (1.0 - p);

    // The painted U-shaped seal is the primary silhouette. Its transparent centre
    // leaves the target readable while a noisy write front exposes the scrolls.
    float art_formed = clamp(flight_gate * flight_progress + impact_gate + miss_gate, 0.0, 1.0);
    float art_scale = mix(0.86, 1.0, smoothstep(0.02, 0.82, art_formed));
    vec2 upright_q = rotate_seal(raw_q, -0.035);
    vec2 art_q = (upright_q - vec2(0.0, 0.16)) / art_scale + vec2(0.0, 0.16);
    vec2 art_uv = (art_q - vec2(-0.76, -0.60)) / vec2(1.52);
    vec2 art_cell = floor(art_uv * vec2(9.0, 11.0));
    float art_cell_hash = seal_hash(art_cell + vec2(seed * 0.01, 13.0));
    float burn_scatter = impact_gate * smoothstep(0.46, 1.0, p);
    art_uv += vec2(art_cell_hash - 0.5, -0.20 - art_cell_hash * 0.28)
        * burn_scatter * burn_scatter * 0.18;
    float art_noise = seal_noise(art_uv * 24.0 + vec2(seed * 0.013, -elapsed * 0.16));
    float write_front = art_formed * 1.36 - 0.18;
    float art_reveal = 1.0 - smoothstep(write_front - 0.055, write_front + 0.045,
        art_uv.y + art_noise * 0.055);
    float art_dissolve = smoothstep(burn_scatter * 1.30 - 0.24,
        burn_scatter * 1.30 + 0.14, art_noise);
    vec4 apparition = texture(apparition_texture, art_uv);
    float art_bounds = step(0.0, art_uv.x) * step(art_uv.x, 1.0)
        * step(0.0, art_uv.y) * step(art_uv.y, 1.0);
    float art_alpha = apparition.a * art_bounds * art_reveal * art_dissolve
        * fade * released * 0.92;
    vec3 art_color = apparition.rgb
        + vec3(0.15, 0.05, 0.22) * (1.0 - art_dissolve)
        + vec3(0.34, 0.18, 0.03) * burn_scatter * (1.0 - art_noise);

    float paper_noise = seal_noise(q * 12.0 + vec2(seed * 0.011, 2.0));
    float paper = soft_paper(q + vec2(0.0, 0.015), vec2(0.44, 0.53), paper_noise)
        * arrival * fade * released;
    float paper_inner = soft_paper(q, vec2(0.385, 0.47), paper_noise) * paper;
    float paper_edge = max(paper - paper_inner, 0.0);
    float paper_fiber = paper * seal_noise(q * vec2(34.0, 11.0) + vec2(0.0, seed * 0.01));

    float drift = sin(elapsed * 2.0 + seed * 0.03) * 0.035;
    float charms = charm_strip(q, vec2(-0.61, -0.04 + drift), -0.28, 0.90)
        + charm_strip(q, vec2(0.60, 0.06 - drift), 0.24, 0.84)
        + charm_strip(q, vec2(0.39, -0.49 + drift * 0.5), -0.52, 0.58);
    charms *= arrival * fade * (0.55 + 0.45 * smoothstep(0.22, 0.72, reveal));

    float script_core = binding_script(q, reveal, 1.0) * fade * released;
    float script_halo = binding_script(q * 0.985, reveal, 1.34) * fade * released;
    script_halo = max(script_halo - script_core * 0.48, 0.0);
    float brush_shadow = binding_script(q + vec2(0.018, 0.024), reveal, 1.22)
        * fade * released;

    float press = impact_gate * sin(clamp(p / 0.36, 0.0, 1.0) * 3.14159265);
    float emboss = binding_script(q - vec2(0.010, 0.014), smoothstep(0.0, 0.44, p), 0.72)
        * press * released;
    float stamp_r = length(q * vec2(1.0, 1.10));
    float stamp_arc = (1.0 - smoothstep(0.018, 0.070,
        abs(stamp_r - (0.49 - press * 0.045)))) * press;
    stamp_arc *= 0.54 + 0.46 * pow(max(0.0, sin(atan(q.y, q.x) * 5.0 + 0.7)), 8.0);
    float pressure = exp(-stamp_r * 8.0) * press;

    float burn_phase = impact_gate * smoothstep(0.28, 0.48, p)
        * (1.0 - smoothstep(0.80, 1.0, p));
    float burn_front = (1.0 - smoothstep(0.018, 0.080,
        abs(max(abs(q.x) / 0.44, abs(q.y) / 0.53) - (0.96 - p * 0.18))))
        * paper * burn_phase;
    vec2 ember_space = (q + vec2(elapsed * 0.10, -elapsed * 0.30)) * 17.0;
    vec2 ember_cell = floor(ember_space);
    vec2 ember_dot = fract(ember_space) - vec2(0.5);
    float ember_seed = seal_hash(ember_cell + vec2(seed * 0.01));
    float embers = smoothstep(0.82, 0.98, ember_seed)
        * (1.0 - smoothstep(0.035, 0.18, length(ember_dot))) * burn_phase;
    embers *= smoothstep(0.18, 0.72, stamp_r) * (1.0 - smoothstep(0.76, 1.02, stamp_r));
    float ash = seal_noise(q * 13.0 + vec2(-elapsed * 0.20, elapsed * 0.42))
        * smoothstep(0.42, 0.68, p) * (1.0 - p) * paper * impact_gate;

    float miss_slip = miss_gate * smoothstep(0.04, 0.34, p) * (1.0 - p);
    float miss_smear = (1.0 - smoothstep(0.020, 0.075,
        abs(q.y + q.x * 0.22 - p * 0.28)))
        * smoothstep(-0.54, -0.22, q.x) * (1.0 - smoothstep(0.18, 0.58, q.x))
        * miss_slip;

    vec2 ground_q = (world_position - endpoint_ground) / w * vec2(1.0, 3.2);
    float ground_press = (1.0 - smoothstep(0.018, 0.078,
        abs(length(ground_q) - (0.30 + press * 0.20)))) * press;

    vec3 neutral_tint = clamp(tint, vec3(0.74), vec3(1.16));
    vec3 parchment_shadow = vec3(0.17, 0.045, 0.20) * neutral_tint;
    vec3 parchment = vec3(0.62, 0.24, 0.58) * neutral_tint;
    vec3 black_ink = vec3(0.045, 0.010, 0.070) * neutral_tint;
    vec3 royal_violet = vec3(0.47, 0.08, 0.74) * neutral_tint;
    vec3 seal_gold = vec3(1.20, 0.56, 0.10);
    vec3 hot_gold = vec3(1.45, 1.02, 0.40);
    vec3 shield_blue = vec3(0.38, 0.80, 1.24);
    float paper_weight = paper * 0.035 + paper_fiber * 0.018 + charms * 0.050;
    float dark_weight = fizzle + traveling_ink * 0.42 + brush_shadow * 0.16
        + script_core * 0.13 + ash * 0.42;
    float violet_weight = source_ink + paper_edge * 0.10 + script_halo * 0.18
        + charms * 0.12 + miss_smear;
    float gold_weight = brush_head * 0.72 + emboss * (0.28 + critical * 0.08)
        + stamp_arc * 0.20 + pressure * 0.20 + burn_front * 0.62
        + embers + ground_press * 0.48 + source_bloom * 0.42;
    vec3 gold_color = mix(seal_gold, hot_gold, clamp(emboss + burn_front + embers, 0.0, 1.0));
    gold_color = mix(gold_color, shield_blue, clamp(blocked + shielded, 0.0, 1.0) * 0.50);
    vec3 paper_color = mix(parchment_shadow, parchment, 0.58 + paper_fiber * 0.22);
    vec3 color = (paper_color * paper_weight
        + mix(black_ink, royal_violet, 0.48) * dark_weight
        + royal_violet * violet_weight + gold_color * gold_weight)
        / max(paper_weight + dark_weight + violet_weight + gold_weight, 0.001);
    float alpha = paper * 0.025 + paper_edge * 0.055 + paper_fiber * 0.014
        + charms * 0.060 + source_ink * 0.40 + source_bloom * 0.26 + fizzle * 0.34
        + traveling_ink * 0.38 + brush_head * 0.68 + brush_shadow * 0.13
        + script_core * 0.16 + script_halo * 0.07 + emboss * 0.26
        + stamp_arc * 0.18 + pressure * 0.14 + burn_front * 0.70
        + embers * 0.82 + ash * 0.26 + miss_smear * 0.42 + ground_press * 0.42;
    vec2 edge = smoothstep(vec2(0.0), vec2(0.035), carrier_uv)
        * smoothstep(vec2(0.0), vec2(0.035), vec2(1.0) - carrier_uv);
    float fx_alpha = min(alpha, 0.82);
    float combined_alpha = art_alpha + fx_alpha * (1.0 - art_alpha);
    vec3 combined_color = (art_color * art_alpha
        + color * fx_alpha * (1.0 - art_alpha)) / max(combined_alpha, 0.001);
    COLOR = vec4(combined_color, min(combined_alpha, 0.95) * edge.x * edge.y * COLOR.a);
}
