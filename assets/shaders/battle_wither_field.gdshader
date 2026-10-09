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
uniform vec3 tint : source_color = vec3(0.29, 0.55, 0.19);
varying vec2 wither_uv;
varying vec2 world_position;

void vertex() {
    wither_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_wither(vec2 p) {
    p = fract(p * vec2(221.13, 337.71));
    p += dot(p, p.yx + 29.83 + seed * 0.031);
    return fract(p.x * p.y);
}

float noise_wither(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_wither(i), hash_wither(i + vec2(1.0, 0.0)), f.x),
        mix(hash_wither(i + vec2(0.0, 1.0)), hash_wither(i + vec2(1.0)), f.x), f.y);
}

float fbm_wither(vec2 p) {
    float value = noise_wither(p) * 0.54;
    p = p * 2.05 + vec2(13.8, 4.6);
    value += noise_wither(p) * 0.29;
    p = p * 2.16 + vec2(2.9, 18.2);
    return value + noise_wither(p) * 0.17;
}

float wither_envelope() {
    float warning = (formation * 0.08 + travel * 0.05) * (1.0 - step(0.001, contact));
    float drain = smoothstep(0.0, 0.17, contact) * (1.0 - smoothstep(0.22, 0.46, contact));
    float collapse = smoothstep(0.18, 0.39, contact) * (1.0 - smoothstep(0.58, 0.82, contact));
    float rot = smoothstep(0.62, 0.80, contact) * (1.0 - smoothstep(0.91, 1.0, contact));
    return clamp(warning + drain + collapse * 0.78 + rot * 0.37, 0.0, 1.0)
        * (1.0 - dissipation * 0.35);
}

float leaf_particle(vec2 p, float scale, float salt) {
    vec2 grid_p = p * scale + vec2(salt, -elapsed * 0.62 + salt * 1.3);
    vec2 cell = floor(grid_p);
    vec2 local = fract(grid_p) - 0.5;
    float angle = hash_wither(cell + salt) * 6.28318 + elapsed * (hash_wither(cell + 7.2) - 0.5);
    vec2 axis = vec2(cos(angle), sin(angle));
    vec2 tangent = vec2(-axis.y, axis.x);
    vec2 rotated = vec2(dot(local, axis), dot(local, tangent));
    float body = 1.0 - smoothstep(0.055, 0.16,
        length(rotated * vec2(0.62, 2.8)));
    float notch = smoothstep(-0.02, 0.08, abs(rotated.x) - abs(rotated.y) * 0.23);
    return body * notch * step(0.73, hash_wither(cell + 3.1));
}

vec4 wither_cell() {
    vec2 p = (wither_uv - vec2(0.5, 0.70)) * vec2(2.20, 2.62);
    vec2 world = world_position * 0.43;
    float radius = length(p * vec2(0.82, 1.12));
    float angle = atan(p.y, p.x);
    float inward_time = elapsed * 0.52;
    vec2 suction_coord = vec2(radius * 4.1 + inward_time * 1.35,
        angle * 1.38 - inward_time * 0.47);
    float broad = fbm_wither(suction_coord + world);
    float fine = fbm_wither(suction_coord * 2.16 + vec2(7.3, 2.1) - world * 0.63);
    float world_decay = fbm_wither(world_position * vec2(1.17, 0.88)
        + vec2(elapsed * 0.21, -elapsed * 0.29) + seed * 0.014);
    float world_lobe = smoothstep(0.32, 0.68, world_decay)
        * (0.65 + 0.35 * fbm_wither(world_position * 2.6 - vec2(elapsed * 0.33, 0.0)));
    vec2 warp = vec2(fbm_wither(p * 2.0 + world + inward_time),
        fbm_wither(p.yx * 2.4 - world - inward_time * 0.62)) - 0.5;
    vec2 q = p + warp * vec2(0.16, 0.10);
    float bank = 1.0 - smoothstep(0.34 + broad * 0.19, 1.08, length(q * vec2(0.78, 1.16)));
    bank *= 1.0 - smoothstep(0.76, 1.31, abs(q.y));
    float cloud = smoothstep(0.26, 0.68, broad * 0.62 + fine * 0.38) * bank;
    cloud = max(cloud * 0.72, world_lobe * 0.69
        * (1.0 - smoothstep(0.74, 1.34, abs(q.y))));
    float inward_stream = 1.0 - smoothstep(0.025, 0.095,
        abs(sin(angle * 6.0 + radius * 18.0 + inward_time * 2.1)));
    inward_stream *= bank * smoothstep(0.25, 0.84, radius) * 0.52;
    float leaves = leaf_particle(p + normalize(p + vec2(0.001)) * inward_time * 0.09, 5.4, 2.2)
        + leaf_particle(p * vec2(1.08, 0.93) - normalize(p + vec2(0.001)) * inward_time * 0.12,
            7.1, 8.6) * 0.74;
    leaves *= bank;
    float spores = step(0.88, hash_wither(floor((p + vec2(inward_time)) * 13.0)))
        * (1.0 - smoothstep(0.018, 0.080, length(fract((p + inward_time) * 13.0) - 0.5)))
        * bank;
    vec2 floor_p = (wither_uv - vec2(0.5, 0.845)) * vec2(2.0, 6.2);
    float ground_shadow = exp(-dot(floor_p * vec2(0.69, 1.24), floor_p * vec2(0.69, 1.24)) * 1.72);
    float root_veins = 1.0 - smoothstep(0.022, 0.080,
        abs(sin(atan(floor_p.y, floor_p.x) * 7.0 + length(floor_p) * 10.0 + inward_time)));
    root_veins *= ground_shadow * smoothstep(0.20, 0.78, length(floor_p));
    float self_shadow = exp(-(cloud * 1.62
        + fbm_wither(q * 2.2 + vec2(-0.11, -0.16)) * bank * 0.60));
    float directional_light = clamp(0.31 - q.x * 0.32 - q.y * 0.22, 0.0, 1.0);
    vec3 rot_black = vec3(0.012, 0.018, 0.010);
    vec3 bruise_purple = vec3(0.19, 0.025, 0.22);
    vec3 sick_green = mix(vec3(0.20, 0.48, 0.10), tint * vec3(0.68, 0.78, 0.56), 0.44);
    vec3 leaf_brown = vec3(0.52, 0.20, 0.045);
    vec3 spore_gold = vec3(1.12, 0.69, 0.16);
    vec3 color = mix(rot_black, bruise_purple, broad * 0.48 + cloud * 0.28);
    color = mix(color, sick_green, fine * cloud * 0.63);
    color *= 0.38 + self_shadow * 0.43 + directional_light * 0.51;
    color += vec3(0.26, 0.64, 0.09) * cloud * world_lobe * (0.48 + directional_light * 0.31);
    color += vec3(0.44, 0.055, 0.52) * cloud
        * smoothstep(0.44, 0.74, 1.0 - world_decay) * 0.72;
    color += mix(bruise_purple, sick_green, broad) * inward_stream * 0.57;
    color += mix(leaf_brown, spore_gold, hash_wither(floor(p * 9.0))) * leaves * 0.96;
    color += spore_gold * spores * (0.56 + contact_flash * 0.42);
    color += mix(vec3(0.11, 0.26, 0.055), spore_gold, contact_flash)
        * (ground_shadow * 0.14 + root_veins * (0.28 + contact * 0.37));
    float alpha = cloud * 0.78 + inward_stream * 0.19 + leaves * 0.68 + spores * 0.53
        + ground_shadow * 0.13 + root_veins * 0.29;
    return vec4(color, min(alpha * wither_envelope(), 0.65));
}

vec4 wither_mobile() {
    vec2 p = (wither_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float projectile = 1.0 - smoothstep(0.40, 0.86, length(vec2(along * 0.70, across * 1.20)));
    float tail = smoothstep(-1.08, -0.22, along) * (1.0 - smoothstep(-0.18, 0.33, along))
        * (1.0 - smoothstep(0.10, 0.57, abs(across)));
    float caster_vortex = 1.0 - smoothstep(0.42, 0.91, length(p * vec2(0.82, 1.13)));
    float barrier_bank = (1.0 - smoothstep(0.61, 0.97, abs(p.x)))
        * (1.0 - smoothstep(0.65, 1.03, abs(p.y)))
        * (0.72 + noise_wither(p * 4.0 - elapsed * 0.31) * 0.28);
    float silhouette = (projectile + tail * 0.52) * projectile_mode
        + caster_vortex * caster_mode + barrier_bank * barrier_mode;
    float radius = length(p);
    float angle = atan(p.y, p.x);
    float suction = fbm_wither(vec2(radius * 5.0 + elapsed * 0.74,
        angle * 1.6 - elapsed * 0.42));
    float density = smoothstep(0.29, 0.72, suction + silhouette * 0.28) * silhouette;
    float stream = 1.0 - smoothstep(0.020, 0.077,
        abs(sin(angle * 6.0 + radius * 17.0 + elapsed * 1.7)));
    stream *= density;
    float leaves = leaf_particle(p + normalize(p + vec2(0.001)) * elapsed * 0.08, 6.0, 5.1)
        * silhouette;
    float light = clamp(0.32 - p.x * 0.32 - p.y * 0.21, 0.0, 1.0)
        * exp(-density * 1.46);
    vec3 color = mix(vec3(0.013, 0.016, 0.010), vec3(0.19, 0.030, 0.22), suction);
    color = mix(color, mix(vec3(0.18, 0.48, 0.095), tint, 0.44), density * 0.67);
    color *= 0.38 + light * 0.86;
    color += vec3(0.36, 0.61, 0.12) * stream * 0.49;
    color += mix(vec3(0.52, 0.20, 0.04), vec3(1.12, 0.70, 0.16), contact_flash)
        * leaves * 0.93;
    float alpha = (density * 0.59 + stream * 0.28 + leaves * 0.61 + tail * projectile_mode * 0.18)
        * smoothstep(0.0, 0.23, formation + travel) * (1.0 - dissipation);
    return vec4(color, alpha);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? wither_cell() : wither_mobile();
    if (effect_mode < 0.5) {
        // Erode the complete density layer too; world-space cloud additions
        // must not expose the rectangular drawing carrier.
        float contour_a = fbm_wither(world_position * 2.1 + vec2(elapsed * 0.17, -elapsed * 0.23));
        float contour_b = fbm_wither(world_position * 2.7 + vec2(6.8, 2.3) - elapsed * 0.13);
        vec2 volume_p = (wither_uv - vec2(0.5, 0.59)) * vec2(2.18, 2.10);
        volume_p += (vec2(contour_a, contour_b) - vec2(0.5)) * 0.25;
        float volume_mask = 1.0 - smoothstep(0.52 + contour_b * 0.14, 1.00, length(volume_p));
        vec2 ground_p = (wither_uv - vec2(0.5, 0.845)) * vec2(2.16, 6.20);
        float ground_mask = 1.0 - smoothstep(0.61 + contour_a * 0.10, 1.02, length(ground_p));
        result.a *= max(volume_mask, ground_mask);
    }
    float edge_width = effect_mode < 0.5 ? 0.16 : 0.050;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), wither_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - wither_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
