shader_type canvas_item;
render_mode unshaded;

uniform float effect_mode = 0.0;
uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float travel : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float contact_flash : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec2 map_origin = vec2(0.0);
uniform vec2 flow_bias = vec2(1.0, 0.0);
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(0.16, 0.55, 0.94);
varying vec2 force_uv;
varying vec2 world_position;

void vertex() {
    force_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_force(vec2 p) {
    p = fract(p * vec2(269.51, 183.37));
    p += dot(p, p.yx + 32.41 + seed * 0.019);
    return fract(p.x * p.y);
}

float noise_force(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_force(i), hash_force(i + vec2(1.0, 0.0)), f.x),
        mix(hash_force(i + vec2(0.0, 1.0)), hash_force(i + vec2(1.0)), f.x), f.y);
}

float fbm_force(vec2 p) {
    float value = noise_force(p) * 0.55;
    p = p * 2.06 + vec2(12.1, 5.4);
    value += noise_force(p) * 0.29;
    p = p * 2.19 + vec2(3.7, 17.2);
    return value + noise_force(p) * 0.16;
}

float force_envelope() {
    float strike = contact_flash * 0.82;
    float split = smoothstep(0.0, 0.17, contact)
        * (1.0 - smoothstep(0.34, 0.59, contact));
    float echo = smoothstep(0.25, 0.46, contact)
        * (1.0 - smoothstep(0.73, 0.98, contact));
    return clamp(strike + split + echo * 0.64, 0.0, 1.0)
        * (1.0 - dissipation * 0.42);
}

float folded_fragment(vec2 p, vec2 center, float angle, vec2 scale, float salt) {
    vec2 axis = vec2(cos(angle), sin(angle));
    vec2 normal = vec2(-axis.y, axis.x);
    vec2 q = p - center;
    vec2 local = vec2(dot(q, axis), dot(q, normal)) / scale;
    float wedge = max(abs(local.y) * 1.34, abs(local.x) + local.y * 0.43);
    float shape = 1.0 - smoothstep(0.57, 0.88, wedge);
    float torn = smoothstep(0.21, 0.68, noise_force(local * 4.8 + salt));
    return shape * (0.42 + torn * 0.58);
}

float broken_wave(vec2 p, float radius, float salt) {
    float polar = atan(p.y, p.x);
    float jitter = (noise_force(vec2(polar * 3.1 + salt, seed * 0.01)) - 0.5) * 0.13;
    float ring = 1.0 - smoothstep(0.030, 0.105, abs(length(p * vec2(0.79, 1.18)) - radius - jitter));
    float gaps = smoothstep(0.29, 0.67,
        noise_force(vec2(polar * 5.3 + salt, radius * 13.0 - elapsed * 0.39)));
    return ring * gaps;
}

vec4 force_cell() {
    vec2 p = (force_uv - vec2(0.5, 0.73)) * vec2(2.14, 2.82);
    vec2 ground_p = (force_uv - vec2(0.5, 0.84)) * vec2(2.08, 5.75);
    float grain = fbm_force(world_position * vec2(1.19, 0.87)
        + vec2(elapsed * 0.19, seed * 0.012));

    float wave_radius = mix(0.12, 0.93, smoothstep(0.0, 0.72, contact));
    float shock_a = broken_wave(ground_p, wave_radius, 2.7);
    float shock_b = broken_wave(ground_p, max(0.08, wave_radius - 0.24), 8.3)
        * smoothstep(0.12, 0.35, contact);
    float crossing_a = 1.0 - smoothstep(0.028, 0.095,
        abs(p.x * 0.72 + p.y * 0.53 + (grain - 0.5) * 0.16));
    float crossing_b = 1.0 - smoothstep(0.026, 0.086,
        abs(p.x * 0.64 - p.y * 0.69 + (grain - 0.5) * 0.13));
    float cross_extent = 1.0 - smoothstep(0.55, 1.08, length(p));
    float cross_gaps = smoothstep(0.31, 0.69,
        noise_force(p * vec2(8.1, 4.7) + seed * 0.02));
    float crossing = min(crossing_a + crossing_b, 1.0) * cross_extent * cross_gaps;

    float shard_a = folded_fragment(p, vec2(-0.37, -0.02), -0.28, vec2(0.52, 0.22), 2.0);
    float shard_b = folded_fragment(p, vec2(0.31, 0.06), 2.67, vec2(0.46, 0.19), 5.4);
    float shard_c = folded_fragment(p, vec2(-0.05, 0.32), 1.43, vec2(0.38, 0.17), 9.1);
    float shard_d = folded_fragment(p, vec2(0.12, -0.29), -1.58, vec2(0.33, 0.15), 12.7);
    float fragments = min(shard_a + shard_b + shard_c + shard_d, 1.0);
    fragments *= 0.47 + contact_flash * 0.53;

    float floor_bruise = exp(-dot(ground_p * vec2(0.74, 1.21),
        ground_p * vec2(0.74, 1.21)) * 1.47);
    float facet_line = 1.0 - smoothstep(0.020, 0.076,
        abs(fract((p.x * 0.72 - p.y * 0.49 + grain) * 4.0) - 0.5));
    facet_line *= fragments;
    float directional_light = clamp(0.45 - p.x * 0.34 - p.y * 0.23, 0.0, 1.0);
    vec3 ink = vec3(0.018, 0.07, 0.18);
    vec3 lapis = mix(vec3(0.035, 0.31, 0.79), tint, 0.57);
    vec3 azure = vec3(0.12, 0.77, 1.10);
    vec3 white_force = vec3(0.82, 1.05, 1.24);
    vec3 color = ink * floor_bruise * 0.48;
    color += lapis * (fragments * (0.55 + directional_light * 0.45) + shock_a * 0.62);
    color += azure * (shock_b * 0.68 + crossing * 0.57 + facet_line * 0.52);
    color += white_force * (crossing * contact_flash * 0.81 + facet_line * contact_flash * 0.64);
    float alpha = floor_bruise * 0.12 + fragments * 0.65 + shock_a * 0.49
        + shock_b * 0.40 + crossing * 0.48 + facet_line * 0.27;
    return vec4(color, min(alpha * force_envelope(), 0.70));
}

vec4 force_mobile() {
    vec2 p = (force_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float bolt = (1.0 - smoothstep(0.12, 0.49, abs(across) + max(-along, 0.0) * 0.23))
        * (1.0 - smoothstep(0.51, 1.08, abs(along)));
    float crossed_fan = (1.0 - smoothstep(0.08, 0.19,
        min(abs(p.x + p.y * 0.72), abs(p.x - p.y * 0.72))))
        * (1.0 - smoothstep(0.46, 1.03, length(p)));
    float fractured_wall = (1.0 - smoothstep(0.61, 0.98, abs(p.x)))
        * (1.0 - smoothstep(0.64, 1.03, abs(p.y)))
        * smoothstep(0.24, 0.67, noise_force(p * 5.2 + elapsed * 0.17));
    float silhouette = bolt * projectile_mode + crossed_fan * caster_mode
        + fractured_wall * barrier_mode;
    float crease = 1.0 - smoothstep(0.023, 0.086,
        abs(sin(p.x * 7.3 + p.y * 5.6 + noise_force(p * 3.1) * 4.1)));
    crease *= silhouette;
    vec3 color = mix(vec3(0.02, 0.12, 0.34), mix(vec3(0.06, 0.45, 0.94), tint, 0.52),
        noise_force(p * 4.0));
    color += vec3(0.16, 0.83, 1.14) * crease * 0.72;
    color += vec3(0.87, 1.08, 1.22) * crease * contact_flash * 0.58;
    float alpha = (silhouette * 0.59 + crease * 0.38)
        * smoothstep(0.0, 0.22, formation + travel) * (1.0 - dissipation);
    return vec4(color, alpha);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? force_cell() : force_mobile();
    float edge_width = effect_mode < 0.5 ? 0.15 : 0.052;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), force_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - force_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
