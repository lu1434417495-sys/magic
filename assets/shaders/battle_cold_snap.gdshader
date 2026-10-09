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
uniform vec3 tint : source_color = vec3(0.68, 0.91, 1.0);
varying vec2 frost_uv;
varying vec2 world_position;

void vertex() {
    frost_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_frost(vec2 p) {
    p = fract(p * vec2(127.17, 311.73));
    p += dot(p, p.yx + 37.19 + seed * 0.027);
    return fract(p.x * p.y);
}

float noise_frost(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_frost(i), hash_frost(i + vec2(1.0, 0.0)), f.x),
        mix(hash_frost(i + vec2(0.0, 1.0)), hash_frost(i + vec2(1.0)), f.x), f.y);
}

float fbm_frost(vec2 p) {
    float value = noise_frost(p) * 0.56;
    p = p * 2.09 + vec2(8.7, 3.2);
    value += noise_frost(p) * 0.28;
    p = p * 2.17 + vec2(2.6, 14.9);
    return value + noise_frost(p) * 0.16;
}

float snap_envelope() {
    float bite = contact_flash * 0.76;
    float fracture = smoothstep(0.0, 0.18, contact)
        * (1.0 - smoothstep(0.30, 0.57, contact));
    float recoil = smoothstep(0.22, 0.43, contact)
        * (1.0 - smoothstep(0.72, 0.98, contact));
    return clamp(bite + fracture + recoil * 0.73, 0.0, 1.0)
        * (1.0 - dissipation * 0.48);
}

float broken_ray(vec2 p, float angle, float salt, float reach) {
    vec2 axis = vec2(cos(angle), sin(angle));
    vec2 normal = vec2(-axis.y, axis.x);
    float along = dot(p, axis);
    float across = dot(p, normal);
    float kink = (noise_frost(vec2(along * 7.2 + salt, salt)) - 0.5) * 0.18;
    float seam = 1.0 - smoothstep(0.014, 0.056, abs(across - kink));
    float segment = smoothstep(0.08, 0.22, along)
        * (1.0 - smoothstep(reach - 0.20, reach, along));
    float chipped = smoothstep(0.26, 0.72,
        noise_frost(vec2(along * 15.0 + salt * 2.7, across * 8.0)));
    return seam * segment * (0.50 + chipped * 0.50);
}

float ice_shard(vec2 p, vec2 center, float angle, float scale, float salt) {
    vec2 axis = vec2(cos(angle), sin(angle));
    vec2 normal = vec2(-axis.y, axis.x);
    vec2 q = p - center;
    vec2 local = vec2(dot(q, axis), dot(q, normal)) / scale;
    float taper = abs(local.y) + max(abs(local.x) - 0.15, 0.0) * 0.32;
    float body = (1.0 - smoothstep(0.10, 0.31, taper))
        * (1.0 - smoothstep(0.43, 1.0, abs(local.x)));
    float chip = smoothstep(0.18, 0.72,
        noise_frost(local * vec2(5.7, 11.0) + salt));
    return body * (0.62 + chip * 0.38);
}

vec4 cold_cell() {
    vec2 ground_p = (frost_uv - vec2(0.5, 0.83)) * vec2(2.08, 5.85);
    float radius = length(ground_p);
    float angle = atan(ground_p.y, ground_p.x);
    float world_grain = fbm_frost(world_position * vec2(1.33, 0.91)
        + vec2(seed * 0.013, -elapsed * 0.23));

    float backwash_phase = clamp(contact * 1.34, 0.0, 1.0);
    float outbound = 1.0 - smoothstep(0.045, 0.135,
        abs(radius - mix(0.10, 0.88, smoothstep(0.0, 0.52, contact))));
    float returning = 1.0 - smoothstep(0.035, 0.115,
        abs(radius - mix(0.92, 0.22, smoothstep(0.38, 0.94, backwash_phase))));
    outbound *= 1.0 - smoothstep(0.48, 0.75, contact);
    returning *= smoothstep(0.29, 0.53, contact);
    float chipped_ring = max(outbound, returning * 0.82)
        * smoothstep(0.24, 0.70, world_grain + noise_frost(vec2(angle * 3.1, radius * 8.0)) * 0.35);

    float fissures = broken_ray(ground_p, -2.72, 1.3, 0.92)
        + broken_ray(ground_p, -1.86, 3.7, 0.74)
        + broken_ray(ground_p, -0.72, 6.1, 0.88)
        + broken_ray(ground_p, 0.16, 9.4, 0.69)
        + broken_ray(ground_p, 1.08, 12.8, 0.83)
        + broken_ray(ground_p, 2.13, 16.2, 0.76);
    fissures = min(fissures, 1.0) * (0.42 + contact_flash * 0.58);

    float ice_skin = exp(-dot(ground_p * vec2(0.76, 1.31),
        ground_p * vec2(0.76, 1.31)) * 1.38);
    float skin_veins = 1.0 - smoothstep(0.018, 0.067,
        abs(sin(ground_p.x * 8.7 + ground_p.y * 5.3 + world_grain * 4.2)));
    skin_veins *= ice_skin * (1.0 - smoothstep(0.72, 1.10, radius));

    vec2 burst_p = (frost_uv - vec2(0.5, 0.69)) * vec2(2.18, 2.58);
    float shard_a = ice_shard(burst_p, vec2(-0.37, 0.15), -0.42, 0.54, 2.1);
    float shard_b = ice_shard(burst_p, vec2(0.30, 0.08), -2.58, 0.48, 5.6);
    float shard_c = ice_shard(burst_p, vec2(-0.08, -0.09), -1.19, 0.43, 8.9);
    float shard_d = ice_shard(burst_p, vec2(0.16, 0.30), 1.95, 0.35, 13.2);
    float shards = min(shard_a + shard_b + shard_c + shard_d, 1.0);
    shards *= 0.48 + contact_flash * 0.52;

    float shard_light = clamp(0.48 - burst_p.x * 0.31 - burst_p.y * 0.27, 0.0, 1.0);
    float cold_shadow = exp(-(shards * 1.21 + chipped_ring * 0.48));
    vec3 deep_blue = vec3(0.025, 0.15, 0.27);
    vec3 glacier = mix(vec3(0.20, 0.68, 0.91), tint, 0.58);
    vec3 white_ice = vec3(1.08, 1.22, 1.27);
    vec3 color = deep_blue * ice_skin * 0.55;
    color += glacier * (chipped_ring * 0.48 + fissures * 0.68 + skin_veins * 0.46);
    color += mix(glacier, white_ice, shard_light) * shards * (0.64 + cold_shadow * 0.52);
    color += white_ice * (fissures * contact_flash * 0.88 + skin_veins * contact_flash * 0.38);
    float alpha = ice_skin * 0.17 + skin_veins * 0.39 + chipped_ring * 0.32
        + fissures * 0.64 + shards * 0.82;
    return vec4(color, min(alpha * snap_envelope(), 0.75));
}

vec4 cold_mobile() {
    vec2 p = (frost_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);

    float splinter = (1.0 - smoothstep(0.09, 0.42,
        abs(across) + max(-along, 0.0) * 0.26))
        * (1.0 - smoothstep(0.50, 1.10, abs(along)));
    float mobile_grain = noise_frost(p * 4.2
        + vec2(-elapsed * 0.34, elapsed * 0.21));
    float projectile_core = 1.0 - smoothstep(0.31, 0.82,
        length(vec2(along * 0.73, across * 1.42)));
    projectile_core *= 0.72 + mobile_grain * 0.28;
    float projectile_tail = smoothstep(-1.04, -0.28, along)
        * (1.0 - smoothstep(-0.24, 0.34, along))
        * (1.0 - smoothstep(0.10, 0.52, abs(across)));
    projectile_tail *= smoothstep(0.18, 0.67,
        noise_frost(vec2(along * 7.6 - elapsed * 0.72, across * 10.2 + seed)));
    float breath = (1.0 - smoothstep(0.42, 0.97, length(p * vec2(0.83, 1.18))))
        * smoothstep(0.21, 0.72, noise_frost(p * 4.6 - elapsed * 0.28));
    float gather_core = 1.0 - smoothstep(0.26, 0.82,
        length((p + vec2(0.0, 0.04)) * vec2(0.88, 1.10)));
    gather_core *= 0.69 + noise_frost(p * 3.2 + vec2(elapsed * 0.24, -elapsed * 0.19)) * 0.31;
    float gather_rim = 1.0 - smoothstep(0.030, 0.115,
        abs(length(p * vec2(0.82, 1.06)) - 0.69
            - (noise_frost(vec2(atan(p.y, p.x) * 4.4, elapsed * 0.27)) - 0.5) * 0.09));
    float broken_shell = (1.0 - smoothstep(0.038, 0.125,
        abs(length(p * vec2(0.76, 1.08)) - 0.68)))
        * smoothstep(0.18, 0.74, noise_frost(vec2(atan(p.y, p.x) * 4.0, elapsed * 0.31)));
    float projectile_mass = max(projectile_core, max(splinter, projectile_tail * 0.72));
    float caster_mass = max(gather_core, max(breath * 0.78, gather_rim * 0.62));
    float silhouette = projectile_mass * projectile_mode + caster_mass * caster_mode
        + broken_shell * barrier_mode;
    float facets = 1.0 - smoothstep(0.025, 0.094,
        abs(sin(p.x * 8.2 - p.y * 5.1 + noise_frost(p * 3.3) * 3.8)));
    facets *= silhouette;
    vec2 sparkle_grid = p * vec2(8.0, 9.5)
        + vec2(elapsed * 0.42, -elapsed * 0.57);
    vec2 sparkle_cell = floor(sparkle_grid);
    vec2 sparkle_local = fract(sparkle_grid) - 0.5;
    float sparkle_pick = step(0.77, hash_frost(sparkle_cell + seed * 0.031));
    float sparkle_shape = 1.0 - smoothstep(0.045, 0.17,
        abs(sparkle_local.x) + abs(sparkle_local.y) * 1.32);
    float sparkles = sparkle_pick * sparkle_shape * silhouette;
    float lower_shadow = smoothstep(-0.64, 0.58, p.y + p.x * 0.24);
    float edge_light = clamp(0.51 - p.x * 0.30 - p.y * 0.24, 0.0, 1.0);
    vec3 deep_ice = vec3(0.012, 0.105, 0.25);
    vec3 blue_ice = mix(vec3(0.12, 0.55, 0.89), tint, 0.42);
    vec3 frost_light = vec3(1.02, 1.18, 1.27);
    vec3 color = mix(deep_ice, blue_ice, mobile_grain * 0.61 + edge_light * 0.27);
    color *= 0.58 + edge_light * 0.66;
    color = mix(color, deep_ice, lower_shadow * silhouette * 0.38);
    color += blue_ice * projectile_tail * projectile_mode * 0.66;
    color += frost_light * facets * (0.56 + contact_flash * 0.38);
    color += frost_light * sparkles * (0.72 + formation * caster_mode * 0.31);
    float alpha = (silhouette * 0.78 + facets * 0.30 + sparkles * 0.34
        + projectile_tail * projectile_mode * 0.22)
        * smoothstep(0.0, 0.16, formation + travel) * (1.0 - dissipation);
    return vec4(color, alpha);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? cold_cell() : cold_mobile();
    float edge_width = effect_mode < 0.5 ? 0.15 : 0.052;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), frost_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - frost_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
