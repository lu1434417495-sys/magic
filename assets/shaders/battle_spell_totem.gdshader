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
uniform vec3 tint : source_color = vec3(0.30, 0.67, 0.35);
varying vec2 totem_uv;
varying vec2 world_position;

void vertex() {
    totem_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_totem(vec2 p) {
    p = fract(p * vec2(211.37, 319.19));
    p += dot(p, p.yx + 27.71 + seed * 0.017);
    return fract(p.x * p.y);
}

float noise_totem(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_totem(i), hash_totem(i + vec2(1.0, 0.0)), f.x),
        mix(hash_totem(i + vec2(0.0, 1.0)), hash_totem(i + vec2(1.0)), f.x), f.y);
}

float fbm_totem(vec2 p) {
    float value = noise_totem(p) * 0.55;
    p = p * 2.11 + vec2(5.8, 14.3);
    value += noise_totem(p) * 0.29;
    p = p * 2.16 + vec2(16.5, 2.9);
    return value + noise_totem(p) * 0.16;
}

vec2 rotate_totem(vec2 p, float angle) {
    float c = cos(angle);
    float s = sin(angle);
    return vec2(c * p.x - s * p.y, s * p.x + c * p.y);
}

float thin_plate(vec2 p, vec2 half_size, float angle) {
    vec2 q = rotate_totem(p, angle);
    float outer = 1.0 - smoothstep(0.015, 0.065,
        max(abs(q.x) - half_size.x, abs(q.y) - half_size.y));
    float corner_cut = smoothstep(half_size.x + half_size.y - 0.14,
        half_size.x + half_size.y + 0.02, abs(q.x) + abs(q.y));
    return outer * (1.0 - corner_cut);
}

float plate_engraving(vec2 p, float angle, float phase) {
    vec2 q = rotate_totem(p, angle);
    float chevron = 1.0 - smoothstep(0.012, 0.043,
        abs(abs(q.x) - (0.075 + abs(q.y) * 0.31)));
    float bars = 1.0 - smoothstep(0.012, 0.038,
        abs(sin(q.y * 24.0 + phase)));
    return max(chevron, bars * 0.57);
}

float totem_envelope() {
    float assemble = smoothstep(0.0, 0.13, contact);
    float dissolve = 1.0 - smoothstep(0.63, 0.96, contact);
    return assemble * dissolve * (1.0 - dissipation * 0.40);
}

vec4 totem_cell() {
    vec2 p = (totem_uv - vec2(0.5, 0.61)) * vec2(2.12, 2.26);
    float lift = smoothstep(0.02, 0.58, contact);
    float separation = smoothstep(0.09, 0.49, contact);
    vec2 p0 = p - vec2(-0.31 * separation, -0.16 - lift * 0.17);
    vec2 p1 = p - vec2(0.02, 0.09 - lift * 0.34);
    vec2 p2 = p - vec2(0.30 * separation, 0.23 - lift * 0.52);
    float plate0 = thin_plate(p0, vec2(0.23, 0.11), -0.17);
    float plate1 = thin_plate(p1, vec2(0.27, 0.105), 0.11);
    float plate2 = thin_plate(p2, vec2(0.20, 0.09), -0.08);
    float plates = max(plate0, max(plate1, plate2));
    float engrave = plate_engraving(p0, -0.17, 1.4) * plate0
        + plate_engraving(p1, 0.11, 3.8) * plate1
        + plate_engraving(p2, -0.08, 6.1) * plate2;
    float chipped = smoothstep(0.31, 0.67,
        fbm_totem(p * 6.2 + world_position * 0.28 + elapsed * 0.10));
    plates *= 0.72 + chipped * 0.28;

    vec2 floor_p = (totem_uv - vec2(0.5, 0.835)) * vec2(2.10, 6.15);
    float seal = 1.0 - smoothstep(0.020, 0.070,
        abs(length(floor_p) - mix(0.24, 0.67, contact)));
    float spokes = 1.0 - smoothstep(0.016, 0.052,
        abs(sin(atan(floor_p.y, floor_p.x) * 6.0 + elapsed * 0.54)
            * length(floor_p)));
    spokes *= smoothstep(0.21, 0.42, length(floor_p))
        * (1.0 - smoothstep(0.56, 0.86, length(floor_p)));
    seal += spokes * 0.51;

    float fragments = 1.0 - smoothstep(0.022, 0.078,
        length(fract((p + vec2(elapsed * 0.08, -elapsed * 0.26)) * vec2(7.0, 6.0)) - 0.5));
    fragments *= smoothstep(0.76, 0.94,
        hash_totem(floor((p + vec2(elapsed * 0.08, -elapsed * 0.26)) * vec2(7.0, 6.0))));
    fragments *= smoothstep(0.34, 0.72, contact);

    float face_light = clamp(0.41 - p.x * 0.36 - p.y * 0.32, 0.0, 1.0);
    float self_shadow = exp(-(plates * 1.22 + engrave * 0.54));
    vec3 umber = vec3(0.18, 0.075, 0.018);
    vec3 amber = vec3(1.08, 0.54, 0.075);
    vec3 emerald = mix(vec3(0.06, 0.56, 0.28), tint, 0.52);
    vec3 pale_green = vec3(0.64, 1.02, 0.62);
    vec3 color = mix(umber, emerald, chipped * 0.58 + face_light * 0.17);
    color *= 0.43 + self_shadow * 0.39 + face_light * 0.40;
    color += mix(amber, emerald, noise_totem(p * 4.1)) * plates * 0.48;
    color += pale_green * engrave * (0.58 + contact_flash * 0.29);
    color += amber * seal * (0.46 + contact_flash * 0.36);
    color += mix(amber, pale_green, hash_totem(floor(p * 7.0))) * fragments * 0.69;
    float alpha = plates * 0.55 + engrave * 0.42 + seal * 0.36 + fragments * 0.53;
    return vec4(color, min(alpha * totem_envelope(), 0.64));
}

vec4 totem_mobile() {
    vec2 p = (totem_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent_axis = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent_axis);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float parcel = 1.0 - smoothstep(0.40, 0.88,
        length(vec2(along * 0.72, across * 1.21)));
    float tail = smoothstep(-1.02, -0.19, along)
        * (1.0 - smoothstep(-0.14, 0.32, along))
        * (1.0 - smoothstep(0.12, 0.55, abs(across)));
    float caster_stack = 1.0 - smoothstep(0.44, 0.91,
        length(p * vec2(0.86, 1.12)));
    float barrier_shards = (1.0 - smoothstep(0.61, 0.97, abs(p.x)))
        * (1.0 - smoothstep(0.58, 1.02, abs(p.y)))
        * (0.67 + noise_totem(p * 4.3 + elapsed * 0.22) * 0.33);
    float silhouette = (parcel + tail * 0.39) * projectile_mode
        + caster_stack * caster_mode + barrier_shards * barrier_mode;
    float plate_a = thin_plate(p - vec2(-0.16, -0.10), vec2(0.24, 0.10), -0.18);
    float plate_b = thin_plate(p - vec2(0.18, 0.13), vec2(0.20, 0.09), 0.15);
    float plates = max(plate_a, plate_b) * silhouette;
    float engrave = (plate_engraving(p - vec2(-0.16, -0.10), -0.18, 1.7) * plate_a
        + plate_engraving(p - vec2(0.18, 0.13), 0.15, 4.9) * plate_b) * silhouette;
    float light = clamp(0.40 - p.x * 0.36 - p.y * 0.31, 0.0, 1.0)
        * exp(-plates * 1.27);
    vec3 color = mix(vec3(0.18, 0.075, 0.018), mix(vec3(0.06, 0.56, 0.28), tint, 0.52), light);
    color *= 0.48 + light * 0.68;
    color += vec3(1.08, 0.54, 0.075) * plates * 0.53;
    color += vec3(0.64, 1.02, 0.62) * engrave * 0.76;
    float fade = smoothstep(0.0, 0.22, formation + travel) * (1.0 - dissipation);
    float alpha = plates * 0.57 + engrave * 0.47 + tail * projectile_mode * 0.10;
    return vec4(color, alpha * fade);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? totem_cell() : totem_mobile();
    if (effect_mode < 0.5) {
        float contour = fbm_totem(world_position * 2.3 + seed * 0.010);
        vec2 volume_p = (totem_uv - vec2(0.5, 0.61)) * vec2(2.12, 2.26);
        float volume_mask = 1.0 - smoothstep(0.58 + contour * 0.08, 1.10,
            length(volume_p * vec2(0.85, 1.00)));
        vec2 ground_p = (totem_uv - vec2(0.5, 0.835)) * vec2(2.10, 6.15);
        float ground_mask = 1.0 - smoothstep(0.62, 1.03, length(ground_p));
        result.a *= max(volume_mask, ground_mask);
    }
    float edge_width = effect_mode < 0.5 ? 0.15 : 0.052;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), totem_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - totem_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
