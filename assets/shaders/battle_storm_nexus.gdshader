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
uniform vec3 tint : source_color = vec3(0.20, 0.80, 1.0);
varying vec2 storm_uv;
varying vec2 world_position;

void vertex() {
    storm_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_storm(vec2 p) {
    p = fract(p * vec2(207.17, 319.43));
    p += dot(p, p.yx + 36.19 + seed * 0.021);
    return fract(p.x * p.y);
}

float noise_storm(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_storm(i), hash_storm(i + vec2(1.0, 0.0)), f.x),
        mix(hash_storm(i + vec2(0.0, 1.0)), hash_storm(i + vec2(1.0)), f.x), f.y);
}

float fbm_storm(vec2 p) {
    float value = noise_storm(p) * 0.52;
    p = p * 2.07 + vec2(12.4, 3.7);
    value += noise_storm(p) * 0.30;
    p = p * 2.15 + vec2(3.1, 17.2);
    return value + noise_storm(p) * 0.18;
}

float storm_envelope() {
    float warning = (formation * 0.08 + travel * 0.05) * (1.0 - step(0.001, contact));
    float open = smoothstep(0.0, 0.17, contact) * (1.0 - smoothstep(0.22, 0.46, contact));
    float spiral = smoothstep(0.18, 0.39, contact) * (1.0 - smoothstep(0.59, 0.82, contact));
    float trailing_cloud = smoothstep(0.63, 0.81, contact) * (1.0 - smoothstep(0.92, 1.0, contact));
    return clamp(warning + open + spiral * 0.78 + trailing_cloud * 0.34, 0.0, 1.0)
        * (1.0 - dissipation * 0.35);
}

vec4 storm_volume(vec2 p, float silhouette, float local_fade) {
    float radius = length(p * vec2(0.88, 1.12));
    float angle = atan(p.y, p.x);
    float rotation = elapsed * 0.57;
    vec2 spiral_space = vec2(radius * 5.0 - rotation * 1.18,
        angle * 1.44 + rotation);
    float broad = fbm_storm(spiral_space + world_position * 0.27);
    float fine = fbm_storm(spiral_space * 2.11 + vec2(7.8, 2.9) - world_position * 0.19);
    vec2 warp = vec2(fbm_storm(p * 2.1 + vec2(rotation, 3.1)),
        fbm_storm(p.yx * 2.4 + vec2(9.2, -rotation * 0.72))) - 0.5;
    vec2 q = p + warp * 0.14;
    float eroded = smoothstep(0.27, 0.70, broad + silhouette * 0.27) * silhouette;
    float eye = 1.0 - smoothstep(0.07, 0.34, length(q * vec2(0.88, 1.14)));
    float eye_cut = eye * silhouette;
    float cell_mode = 1.0 - step(0.5, effect_mode);
    eye_cut *= mix(1.0, 0.16, cell_mode);
    float arm_phase = sin(angle * 3.0 - radius * 15.0 - rotation * 3.1 + broad * 4.2);
    float spiral_arms = smoothstep(0.27, 0.92, arm_phase) * eroded
        * smoothstep(0.20, 0.48, radius);
    spiral_arms *= mix(1.0, 0.34, cell_mode);
    float torn_edge = smoothstep(0.48, 0.78, fine) * eroded;
    float density = clamp(eroded * 0.74 + spiral_arms * 0.48 + torn_edge * 0.18 - eye_cut * 0.83, 0.0, 1.0);
    float forward_density = fbm_storm((q + vec2(-0.10, -0.13)) * 2.1 + spiral_space * 0.08);
    float self_shadow = exp(-(density * 1.55 + forward_density * silhouette * 0.67));
    float directional_light = clamp(0.33 - q.x * 0.32 - q.y * 0.25, 0.0, 1.0);
    float eye_crescent = smoothstep(0.12, 0.31, radius) * (1.0 - smoothstep(0.31, 0.48, radius));
    eye_crescent *= smoothstep(-0.22, 0.28, q.x - q.y * 0.18) * silhouette;
    eye_crescent *= mix(1.0, 0.18, cell_mode);
    vec3 navy = vec3(0.015, 0.035, 0.14);
    vec3 violet = vec3(0.30, 0.055, 0.56);
    vec3 cyan = mix(vec3(0.035, 0.65, 0.94), tint * vec3(0.72, 0.84, 0.93), 0.42);
    vec3 pale = vec3(0.73, 1.18, 1.30);
    vec3 color = mix(navy, violet, broad * 0.61) * density
        * (0.41 + self_shadow * 0.41 + directional_light * 0.55);
    color += mix(violet, cyan, fine) * spiral_arms * 0.78;
    color += cyan * torn_edge * 0.28;
    color += pale * eye_crescent * (0.34 + contact_flash * 0.58);
    color += cyan * density * contact_flash * 0.13;
    float alpha = density * 0.57 + spiral_arms * 0.18 + torn_edge * 0.13 + eye_crescent * 0.28;
    return vec4(color, alpha * local_fade);
}

vec4 storm_cell() {
    vec2 p = (storm_uv - vec2(0.5, 0.70)) * vec2(2.17, 2.65);
    float broad = fbm_storm(p * 1.7 + world_position * 0.31);
    float silhouette = 1.0 - smoothstep(0.47 + broad * 0.18, 1.06,
        length(p * vec2(0.82, 1.14)));
    vec4 result = storm_volume(p, silhouette, storm_envelope());
    float world_cloud = fbm_storm(world_position * vec2(1.16, 0.86)
        + vec2(-elapsed * 0.23, elapsed * 0.19) + seed * 0.017);
    float world_fine = fbm_storm(world_position * 2.43
        + vec2(elapsed * 0.31, -elapsed * 0.27) + 7.1);
    float world_density = smoothstep(0.29, 0.67, world_cloud * 0.64 + world_fine * 0.36)
        * (1.0 - smoothstep(0.72, 1.33, abs(p.y)));
    float world_stream = 1.0 - smoothstep(0.08, 0.26,
        abs(sin(world_position.x * 2.1 - world_position.y * 1.4
            + world_cloud * 4.8 - elapsed * 0.83)));
    world_stream *= world_density;
    float world_light = clamp(0.34 - p.x * 0.29 - p.y * 0.21, 0.0, 1.0)
        * exp(-world_density * 1.32);
    result.rgb += mix(vec3(0.34, 0.055, 0.60), vec3(0.055, 0.76, 1.04), world_fine)
        * world_density * (0.52 + world_light * 0.43);
    result.rgb += vec3(0.36, 0.91, 1.18) * world_stream * 0.49;
    result.a += (world_density * 0.45 + world_stream * 0.24) * storm_envelope();
    vec2 floor_p = (storm_uv - vec2(0.5, 0.845)) * vec2(2.0, 6.1);
    float floor_shadow = exp(-dot(floor_p * vec2(0.68, 1.25), floor_p * vec2(0.68, 1.25)) * 1.72);
    float curved_glow = 1.0 - smoothstep(0.025, 0.091,
        abs(sin(atan(floor_p.y, floor_p.x) * 3.0 - length(floor_p) * 13.0 - elapsed * 1.4)));
    curved_glow *= floor_shadow * smoothstep(0.20, 0.76, length(floor_p));
    result.rgb += vec3(0.025, 0.37, 0.61) * floor_shadow * 0.14;
    result.rgb += mix(vec3(0.34, 0.08, 0.59), vec3(0.13, 0.86, 1.06), contact_flash)
        * curved_glow * (0.28 + contact * 0.38);
    result.a += (floor_shadow * 0.07 + curved_glow * 0.23) * storm_envelope();
    result.a = min(result.a, 0.65);
    return result;
}

vec4 storm_mobile() {
    vec2 p = (storm_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float projectile = 1.0 - smoothstep(0.39, 0.86, length(vec2(along * 0.70, across * 1.22)));
    float tail = smoothstep(-1.08, -0.20, along) * (1.0 - smoothstep(-0.15, 0.32, along))
        * (1.0 - smoothstep(0.10, 0.58, abs(across)));
    float caster = 1.0 - smoothstep(0.43, 0.91, length(p * vec2(0.84, 1.14)));
    float barrier = (1.0 - smoothstep(0.62, 0.98, abs(p.x)))
        * (1.0 - smoothstep(0.65, 1.03, abs(p.y)))
        * (0.63 + fbm_storm(p * 4.2) * 0.37);
    float silhouette = (projectile + tail * 0.43) * projectile_mode
        + caster * caster_mode + barrier * barrier_mode;
    vec4 result = storm_volume(p, silhouette,
        smoothstep(0.0, 0.22, formation + travel) * (1.0 - dissipation));
    result.rgb += vec3(0.07, 0.53, 0.89) * tail * projectile_mode * 0.27;
    result.a += tail * projectile_mode * 0.13 * (1.0 - dissipation);
    return result;
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? storm_cell() : storm_mobile();
    if (effect_mode < 0.5) {
        // Erode the complete density layer too; world-space cloud additions
        // must not expose the rectangular drawing carrier.
        float contour_a = fbm_storm(world_position * 2.1 + vec2(elapsed * 0.17, -elapsed * 0.23));
        float contour_b = fbm_storm(world_position * 2.7 + vec2(6.8, 2.3) - elapsed * 0.13);
        vec2 volume_p = (storm_uv - vec2(0.5, 0.59)) * vec2(2.18, 2.10);
        volume_p += (vec2(contour_a, contour_b) - vec2(0.5)) * 0.25;
        float volume_mask = 1.0 - smoothstep(0.52 + contour_b * 0.14, 1.00, length(volume_p));
        vec2 ground_p = (storm_uv - vec2(0.5, 0.845)) * vec2(2.16, 6.20);
        float ground_mask = 1.0 - smoothstep(0.61 + contour_a * 0.10, 1.02, length(ground_p));
        result.a *= max(volume_mask, ground_mask);
    }
    float edge_width = effect_mode < 0.5 ? 0.16 : 0.050;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), storm_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - storm_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
