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
uniform vec3 tint : source_color = vec3(0.70, 0.21, 0.92);
varying vec2 star_uv;
varying vec2 world_position;

void vertex() {
    star_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_star(vec2 p) {
    p = fract(p * vec2(193.17, 381.43));
    p += dot(p, p.yx + 37.17 + seed * 0.029);
    return fract(p.x * p.y);
}

float noise_star(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_star(i), hash_star(i + vec2(1.0, 0.0)), f.x),
        mix(hash_star(i + vec2(0.0, 1.0)), hash_star(i + vec2(1.0)), f.x), f.y);
}

float fbm_star(vec2 p) {
    float value = noise_star(p) * 0.52;
    p = p * 2.07 + vec2(3.9, 12.7);
    value += noise_star(p) * 0.30;
    p = p * 2.13 + vec2(17.1, 5.3);
    return value + noise_star(p) * 0.18;
}

float starfall_envelope() {
    float omen = (formation * 0.09 + travel * 0.06) * (1.0 - step(0.001, contact));
    float breach = smoothstep(0.0, 0.16, contact) * (1.0 - smoothstep(0.20, 0.43, contact));
    float rain = smoothstep(0.17, 0.35, contact) * (1.0 - smoothstep(0.58, 0.81, contact));
    float cinders = smoothstep(0.62, 0.80, contact) * (1.0 - smoothstep(0.91, 1.0, contact));
    return clamp(omen + breach + rain * 0.79 + cinders * 0.38, 0.0, 1.0)
        * (1.0 - dissipation * 0.35);
}

float falling_fragment(vec2 p, float speed, float salt) {
    vec2 cells = vec2(7.0, 9.0);
    vec2 shifted = p * cells + vec2(salt, elapsed * speed + salt * 1.7);
    vec2 cell = floor(shifted);
    vec2 local = fract(shifted) - 0.5;
    float chance = step(0.72, hash_star(cell + salt));
    vec2 skew = local + vec2((hash_star(cell + 5.7) - 0.5) * 0.32, 0.0);
    float shard = 1.0 - smoothstep(0.035, 0.15,
        length(skew * vec2(2.8, 0.72)));
    return shard * chance;
}

vec4 starfall_cell() {
    vec2 p = (star_uv - vec2(0.5, 0.57)) * vec2(2.14, 2.28);
    vec2 gate_p = p - vec2(0.0, -0.26);
    float radius = length(gate_p * vec2(0.83, 1.22));
    float angle = atan(gate_p.y, gate_p.x);
    float swirl = fbm_star(vec2(radius * 4.0 - elapsed * 0.62,
        angle * 1.65 + elapsed * 0.34) + world_position * 0.22);
    float world_cloud = fbm_star(world_position * vec2(1.18, 0.86)
        + vec2(-elapsed * 0.16, elapsed * 0.25) + seed * 0.017);
    float world_rift = 1.0 - smoothstep(0.055, 0.18,
        abs(sin(world_position.x * 2.5 + world_position.y * 1.35
            + world_cloud * 5.2 - elapsed * 0.72)));
    world_rift *= smoothstep(0.39, 0.70, world_cloud);
    float cloud_ring = smoothstep(0.18, 0.44, radius)
        * (1.0 - smoothstep(0.62 + swirl * 0.14, 1.02, radius));
    float cloud_density = smoothstep(0.25, 0.69, swirl + cloud_ring * 0.28) * cloud_ring;
    cloud_density = max(cloud_density * 0.62,
        smoothstep(0.34, 0.68, world_cloud) * 0.68
            * (1.0 - smoothstep(0.72, 1.34, abs(p.y))));
    float rift = 1.0 - smoothstep(0.035, 0.12,
        abs(radius - (0.50 + (swirl - 0.5) * 0.09)));
    rift *= (1.0 - smoothstep(0.70, 1.02, radius))
        * smoothstep(0.36, 0.72, swirl + world_cloud * 0.31) * 0.28;
    float gate_core = (1.0 - smoothstep(0.11, 0.45, radius))
        * smoothstep(-0.15, 0.72, gate_p.y + swirl * 0.22);
    float fragments = falling_fragment(p + vec2(0.0, 0.05), 1.85, 2.3)
        + falling_fragment(p * vec2(1.13, 0.92) + vec2(0.19, 0.0), 2.47, 8.9) * 0.77;
    fragments *= (1.0 - smoothstep(-0.75, 0.78, p.y)) * smoothstep(-0.86, 0.18, p.y);
    vec2 floor_p = (star_uv - vec2(0.5, 0.845)) * vec2(2.0, 6.0);
    float floor_glow = exp(-dot(floor_p * vec2(0.73, 1.26), floor_p * vec2(0.73, 1.26)) * 1.55);
    float impact_cracks = 1.0 - smoothstep(0.018, 0.070,
        abs(sin(atan(floor_p.y, floor_p.x) * 6.0 + seed) * length(floor_p)));
    impact_cracks *= floor_glow * smoothstep(0.20, 0.82, length(floor_p));
    float self_shadow = exp(-(cloud_density * 1.58
        + fbm_star(gate_p * 2.5 + vec2(-0.10, -0.13)) * cloud_ring * 0.57));
    float directional_light = clamp(0.33 - gate_p.x * 0.30 - gate_p.y * 0.26, 0.0, 1.0);
    vec3 void_purple = mix(vec3(0.075, 0.010, 0.16), tint * vec3(0.43, 0.31, 0.59), 0.48);
    vec3 gate_gold = vec3(1.24, 0.66, 0.12);
    vec3 fire_orange = vec3(1.36, 0.29, 0.025);
    vec3 hot_core = vec3(1.55, 0.94, 0.36);
    vec3 color = void_purple * (0.37 + self_shadow * 0.45 + directional_light * 0.55);
    color += mix(void_purple, gate_gold, swirl) * cloud_density * 0.72;
    color += mix(void_purple * 1.75, gate_gold, swirl) * rift
        * (0.72 + contact_flash * 0.54);
    color += mix(vec3(0.48, 0.055, 0.78), gate_gold, world_cloud)
        * world_rift * (0.72 + contact_flash * 0.36);
    color += mix(fire_orange, hot_core, hash_star(floor(p * 13.0))) * fragments * 1.42;
    color += mix(fire_orange, gate_gold, floor_glow) * (floor_glow * 0.17
        + impact_cracks * (0.35 + contact * 0.55 + contact_flash));
    color += vec3(0.17, 0.04, 0.31) * gate_core * 0.17;
    float alpha = cloud_density * 0.67 + rift * 0.18 + gate_core * 0.09
        + world_rift * 0.37 + fragments * 0.80 + floor_glow * 0.10 + impact_cracks * 0.28;
    return vec4(color, min(alpha * starfall_envelope(), 0.65));
}

vec4 starfall_mobile() {
    vec2 p = (star_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float projectile = 1.0 - smoothstep(0.37, 0.82, length(vec2(along * 0.72, across * 1.25)));
    float comet_tail = smoothstep(-1.06, -0.15, along) * (1.0 - smoothstep(-0.12, 0.34, along))
        * (1.0 - smoothstep(0.10, 0.53, abs(across)));
    float caster_gate = 1.0 - smoothstep(0.07, 0.22,
        abs(length(p * vec2(0.88, 1.18)) - 0.58));
    float barrier_rift = (1.0 - smoothstep(0.59, 0.93, abs(p.x)))
        * (1.0 - smoothstep(0.66, 1.02, abs(p.y)))
        * (0.67 + noise_star(p * 4.8 + elapsed * 0.41) * 0.33);
    float silhouette = (projectile + comet_tail * 0.56) * projectile_mode
        + caster_gate * caster_mode + barrier_rift * barrier_mode;
    float swirl = fbm_star(vec2(length(p) * 5.0 - elapsed * 0.73,
        atan(p.y, p.x) * 1.8 + elapsed * 0.39));
    float density = smoothstep(0.29, 0.72, swirl + silhouette * 0.27) * silhouette;
    float fissure = 1.0 - smoothstep(0.020, 0.080,
        abs(sin(atan(p.y, p.x) * 5.0 + length(p) * 13.0 - elapsed)));
    fissure *= density;
    float fragment = falling_fragment(p, 1.92, 4.7) * (caster_mode + barrier_mode * 0.45);
    float light = clamp(0.34 - p.x * 0.31 - p.y * 0.24, 0.0, 1.0)
        * exp(-density * 1.35);
    vec3 purple = mix(vec3(0.06, 0.008, 0.15), tint * 0.58, 0.45);
    vec3 color = purple * (0.39 + light * 0.82);
    color += mix(purple, vec3(1.28, 0.64, 0.10), swirl) * density * 0.72;
    color += vec3(1.46, 0.44, 0.045) * fissure * (0.68 + contact_flash * 0.65);
    color += vec3(1.55, 0.82, 0.25) * fragment;
    float alpha = (density * 0.63 + fissure * 0.42 + fragment * 0.64
        + comet_tail * projectile_mode * 0.19)
        * smoothstep(0.0, 0.23, formation + travel) * (1.0 - dissipation);
    return vec4(color, alpha);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? starfall_cell() : starfall_mobile();
    if (effect_mode < 0.5) {
        // Erode the complete density layer too; world-space cloud additions
        // must not expose the rectangular drawing carrier.
        float contour_a = fbm_star(world_position * 2.1 + vec2(elapsed * 0.17, -elapsed * 0.23));
        float contour_b = fbm_star(world_position * 2.7 + vec2(6.8, 2.3) - elapsed * 0.13);
        vec2 volume_p = (star_uv - vec2(0.5, 0.59)) * vec2(2.18, 2.10);
        volume_p += (vec2(contour_a, contour_b) - vec2(0.5)) * 0.25;
        float volume_mask = 1.0 - smoothstep(0.52 + contour_b * 0.14, 1.00, length(volume_p));
        vec2 ground_p = (star_uv - vec2(0.5, 0.845)) * vec2(2.16, 6.20);
        float ground_mask = 1.0 - smoothstep(0.61 + contour_a * 0.10, 1.02, length(ground_p));
        result.a *= max(volume_mask, ground_mask);
    }
    float edge_width = effect_mode < 0.5 ? 0.16 : 0.050;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), star_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - star_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
