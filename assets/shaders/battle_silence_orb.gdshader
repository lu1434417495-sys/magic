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
uniform vec3 tint : source_color = vec3(0.24, 0.22, 0.67);
varying vec2 silence_uv;
varying vec2 world_position;

void vertex() {
    silence_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_silence(vec2 p) {
    p = fract(p * vec2(173.31, 269.53));
    p += dot(p, p.yx + 27.19 + seed * 0.023);
    return fract(p.x * p.y);
}

float noise_silence(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_silence(i), hash_silence(i + vec2(1.0, 0.0)), f.x),
        mix(hash_silence(i + vec2(0.0, 1.0)), hash_silence(i + vec2(1.0)), f.x), f.y);
}

float fbm_silence(vec2 p) {
    float value = noise_silence(p) * 0.56;
    p = p * 2.11 + vec2(6.4, 14.1);
    value += noise_silence(p) * 0.28;
    p = p * 2.17 + vec2(19.2, 2.8);
    return value + noise_silence(p) * 0.16;
}

float impact_envelope() {
    float hush = (formation * 0.08 + travel * 0.05) * (1.0 - step(0.001, contact));
    float crush = smoothstep(0.0, 0.14, contact) * (1.0 - smoothstep(0.22, 0.45, contact));
    float fracture = smoothstep(0.18, 0.38, contact) * (1.0 - smoothstep(0.56, 0.80, contact));
    float vacuum_tail = smoothstep(0.62, 0.79, contact) * (1.0 - smoothstep(0.91, 1.0, contact));
    return clamp(hush + crush + fracture * 0.74 + vacuum_tail * 0.31, 0.0, 1.0)
        * (1.0 - dissipation * 0.35);
}

float fractured_thread(vec2 p, float phase) {
    float angle = atan(p.y, p.x);
    float radius = length(p);
    float broken = step(0.43, noise_silence(vec2(floor(angle * 5.2 + phase), floor(radius * 7.0))));
    float line = 1.0 - smoothstep(0.012, 0.055,
        abs(sin(angle * 6.0 + radius * 17.0 - phase) * radius));
    return line * broken * smoothstep(0.22, 0.50, radius) * (1.0 - smoothstep(0.62, 1.16, radius));
}

vec4 silence_material(vec2 p, float silhouette, float floor_shadow, float local_fade) {
    float motion = elapsed * 0.46;
    float coarse = fbm_silence(p * 2.3 + world_position * 0.29 + vec2(motion, -motion * 0.37));
    vec2 warp = vec2(fbm_silence(p * 3.5 + vec2(2.7, motion)),
        fbm_silence(p.yx * 3.1 + vec2(9.2, -motion * 0.71))) - 0.5;
    vec2 q = p + warp * 0.12;
    float radius = length(q);
    float irregular_shell = 1.0 - smoothstep(0.10, 0.28,
        abs(radius - (0.55 + (coarse - 0.5) * 0.13)));
    float shell_erosion = smoothstep(0.34, 0.69,
        fbm_silence(world_position * 1.9 + q * 2.2 - vec2(motion * 0.43, 0.0)));
    irregular_shell *= 0.28 + shell_erosion * 0.72;
    float cell_mode = 1.0 - step(0.5, effect_mode);
    irregular_shell = mix(irregular_shell,
        smoothstep(0.31, 0.69, coarse + shell_erosion * 0.24) * silhouette,
        cell_mode * 0.72);
    float absorption = (1.0 - smoothstep(0.08, 0.50, radius)) * silhouette;
    absorption *= mix(1.0, 0.26, cell_mode);
    float shell = irregular_shell * silhouette;
    float compression = 1.0 - smoothstep(0.018, 0.068,
        abs(sin(radius * 31.0 + warp.x * 4.0 - elapsed * 2.3)));
    compression *= shell * smoothstep(0.26, 0.58, radius) * mix(1.0, 0.38, cell_mode);
    float sound_threads = fractured_thread(q, floor(elapsed * 3.0) + seed * 0.07) * silhouette;
    float material_density = smoothstep(0.30, 0.74, coarse + shell * 0.29) * shell;
    vec2 light_offset = vec2(-0.065, -0.085);
    float forward_density = fbm_silence((q + light_offset) * 2.3
        + world_position * 0.29 + vec2(motion, -motion * 0.37));
    float self_shadow = exp(-(material_density * 1.55 + forward_density * shell * 0.72));
    float directional_light = clamp(0.27 - q.x * 0.42 - q.y * 0.35, 0.0, 1.0);
    vec3 abyss = vec3(0.004, 0.006, 0.028);
    vec3 indigo = mix(vec3(0.055, 0.045, 0.24), tint * vec3(0.44, 0.55, 0.83), 0.42);
    vec3 cyan = vec3(0.055, 0.82, 1.16);
    vec3 violet = vec3(0.58, 0.12, 1.02);
    vec3 color = mix(abyss, indigo, material_density * 0.72 + directional_light * 0.14);
    color *= 0.28 + self_shadow * 0.42 + directional_light * 0.46;
    color += mix(violet, cyan, coarse) * compression * (0.66 + contact_flash * 0.48);
    color += mix(cyan, violet, noise_silence(q * 8.0)) * sound_threads * 0.88;
    color += indigo * floor_shadow * 0.16;
    color -= absorption * vec3(0.025, 0.020, 0.050);
    float alpha = material_density * 0.58 + shell * 0.26 + compression * 0.34
        + sound_threads * 0.41 + absorption * 0.18 + floor_shadow * 0.09;
    return vec4(max(color, vec3(0.0)), alpha * local_fade);
}

vec4 silence_cell() {
    vec2 p = (silence_uv - vec2(0.5, 0.61)) * vec2(2.08, 2.34);
    float coarse = fbm_silence(p * 2.0 + world_position * 0.37);
    float world_bank = smoothstep(0.32, 0.69,
        fbm_silence(world_position * vec2(1.28, 0.93)
            + vec2(elapsed * 0.18, -elapsed * 0.27) + seed * 0.013));
    float cavity = 1.0 - smoothstep(0.48 + coarse * 0.06, 0.89, length(p * vec2(0.91, 1.06)));
    cavity *= 1.0 - smoothstep(0.71, 1.23, abs(p.y));
    cavity = max(cavity * 0.46, world_bank * 0.72
        * (1.0 - smoothstep(0.70, 1.28, abs(p.y))));
    vec2 floor_p = (silence_uv - vec2(0.5, 0.845)) * vec2(2.0, 6.0);
    float shadow = exp(-dot(floor_p * vec2(0.68, 1.22), floor_p * vec2(0.68, 1.22)) * 2.1);
    vec4 result = silence_material(p, cavity, shadow, impact_envelope());
    float floor_crush = 1.0 - smoothstep(0.03, 0.10,
        abs(length(floor_p) - mix(0.72, 0.37, contact)));
    floor_crush *= smoothstep(0.38, 0.70,
        fbm_silence(world_position * 2.4 + floor_p * 1.3));
    result.rgb += mix(vec3(0.18, 0.07, 0.52), vec3(0.04, 0.66, 0.86), contact)
        * floor_crush * contact * 0.31;
    result.rgb += vec3(0.13, 0.08, 0.43) * world_bank * 0.42;
    result.a += floor_crush * contact * 0.08 * (1.0 - dissipation * 0.35)
        + world_bank * impact_envelope() * 0.19;
    result.a = min(result.a, 0.65);
    return result;
}

vec4 silence_mobile() {
    vec2 p = (silence_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float projectile = 1.0 - smoothstep(0.48, 0.86, length(vec2(along * 0.78, across * 1.17)));
    float caster = 1.0 - smoothstep(0.46, 0.90, length(p * vec2(0.90, 1.08)));
    caster *= 0.78 + 0.22 * smoothstep(-0.84, 0.38, p.y);
    float barrier = (1.0 - smoothstep(0.66, 0.96, abs(p.x)))
        * (1.0 - smoothstep(0.58, 1.02, abs(p.y)))
        * (0.72 + noise_silence(p * 4.0 + elapsed * 0.3) * 0.28);
    float silhouette = projectile * projectile_mode + caster * caster_mode + barrier * barrier_mode;
    float tail = projectile_mode * smoothstep(-1.0, -0.18, along)
        * (1.0 - smoothstep(-0.15, 0.28, along))
        * (1.0 - smoothstep(0.12, 0.55, abs(across)));
    silhouette = clamp(silhouette + tail * 0.44, 0.0, 1.0);
    float fade = smoothstep(0.0, 0.22, formation + travel) * (1.0 - dissipation);
    return silence_material(p, silhouette, 0.0, fade);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? silence_cell() : silence_mobile();
    if (effect_mode < 0.5) {
        // Erode the complete density layer too; world-space cloud additions
        // must not expose the rectangular drawing carrier.
        float contour_a = fbm_silence(world_position * 2.1 + vec2(elapsed * 0.17, -elapsed * 0.23));
        float contour_b = fbm_silence(world_position * 2.7 + vec2(6.8, 2.3) - elapsed * 0.13);
        vec2 volume_p = (silence_uv - vec2(0.5, 0.59)) * vec2(2.18, 2.10);
        volume_p += (vec2(contour_a, contour_b) - vec2(0.5)) * 0.25;
        float volume_mask = 1.0 - smoothstep(0.52 + contour_b * 0.14, 1.00, length(volume_p));
        vec2 ground_p = (silence_uv - vec2(0.5, 0.845)) * vec2(2.16, 6.20);
        float ground_mask = 1.0 - smoothstep(0.61 + contour_a * 0.10, 1.02, length(ground_p));
        result.a *= max(volume_mask, ground_mask);
    }
    float edge_width = effect_mode < 0.5 ? 0.16 : 0.050;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), silence_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - silence_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
