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
uniform vec3 tint : source_color = vec3(0.84, 0.54, 0.16);
varying vec2 sand_uv;
varying vec2 world_position;

void vertex() {
    sand_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_sand(vec2 p) {
    p = fract(p * vec2(161.37, 293.11));
    p += dot(p, p.yx + 35.47 + seed * 0.019);
    return fract(p.x * p.y);
}

float noise_sand(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_sand(i), hash_sand(i + vec2(1.0, 0.0)), f.x),
        mix(hash_sand(i + vec2(0.0, 1.0)), hash_sand(i + vec2(1.0)), f.x), f.y);
}

float fbm_sand(vec2 p) {
    float value = noise_sand(p) * 0.55;
    p = p * 2.08 + vec2(7.2, 13.1);
    value += noise_sand(p) * 0.29;
    p = p * 2.14 + vec2(19.3, 3.7);
    return value + noise_sand(p) * 0.16;
}

float sand_envelope() {
    float warning = (formation * 0.09 + travel * 0.05) * (1.0 - step(0.001, contact));
    float sink = smoothstep(0.0, 0.18, contact) * (1.0 - smoothstep(0.22, 0.47, contact));
    float collapse = smoothstep(0.18, 0.40, contact) * (1.0 - smoothstep(0.58, 0.82, contact));
    float settle = smoothstep(0.64, 0.81, contact) * (1.0 - smoothstep(0.92, 1.0, contact));
    return clamp(warning + sink + collapse * 0.76 + settle * 0.35, 0.0, 1.0)
        * (1.0 - dissipation * 0.35);
}

float grain_particle(vec2 p, float scale, float salt) {
    vec2 grid_p = p * scale + vec2(salt, elapsed * 0.86 + salt * 1.4);
    vec2 cell = floor(grid_p);
    vec2 local = fract(grid_p) - 0.5;
    local.x += (hash_sand(cell + salt) - 0.5) * 0.46;
    float grain = 1.0 - smoothstep(0.035, 0.135, length(local * vec2(1.0, 1.65)));
    return grain * step(0.69, hash_sand(cell + 4.3));
}

vec4 quicksand_cell() {
    vec2 p = (sand_uv - vec2(0.5, 0.845)) * vec2(2.05, 5.8);
    float radius = length(p * vec2(0.84, 1.12));
    float angle = atan(p.y, p.x);
    float sink_time = elapsed * 0.58;
    vec2 radial_flow = vec2(radius * 6.0 + sink_time * 1.65,
        angle * 1.72 - sink_time * 0.42);
    float broad = fbm_sand(radial_flow + world_position * 0.35);
    float fine = fbm_sand(radial_flow * 2.17 + vec2(8.1, 3.4) - world_position * 0.22);
    float world_sand = fbm_sand(world_position * vec2(1.34, 0.93)
        + vec2(-elapsed * 0.29, elapsed * 0.18) + seed * 0.015);
    vec2 warp = vec2(fbm_sand(p * 2.1 + sink_time),
        fbm_sand(p.yx * 2.5 - sink_time * 0.73)) - 0.5;
    vec2 q = p + warp * vec2(0.13, 0.07);
    float footprint = 1.0 - smoothstep(0.52 + broad * 0.18, 1.10,
        length(q * vec2(0.83, 1.14)));
    float cavity = (1.0 - smoothstep(0.08, 0.62, radius)) * footprint;
    float sidewall = smoothstep(0.29, 0.48, radius) * (1.0 - smoothstep(0.56, 0.79, radius))
        * footprint * smoothstep(0.34, 0.69, broad + world_sand * 0.28);
    float folded_ridges = 1.0 - smoothstep(0.025, 0.085,
        abs(sin(radius * 24.0 + angle * 2.4 + broad * 4.1 + sink_time * 1.2)));
    folded_ridges *= footprint * smoothstep(0.24, 0.86, radius);
    float falling = grain_particle(p + normalize(p + vec2(0.001)) * sink_time * 0.11, 7.0, 2.7)
        + grain_particle(p * vec2(1.12, 0.91) - normalize(p + vec2(0.001)) * sink_time * 0.08,
            10.0, 9.2) * 0.68;
    falling *= footprint;
    float density = smoothstep(0.28, 0.71, broad * 0.62 + fine * 0.38) * footprint;
    float forward_density = fbm_sand((q + vec2(-0.10, -0.13)) * 2.2 + radial_flow * 0.08);
    float self_shadow = exp(-(density * 1.35 + forward_density * footprint * 0.72));
    float directional_light = clamp(0.35 - q.x * 0.35 - q.y * 0.28, 0.0, 1.0);
    vec3 pit_brown = vec3(0.030, 0.012, 0.026);
    vec3 ochre = mix(vec3(0.53, 0.23, 0.035), tint * vec3(0.80, 0.72, 0.55), 0.44);
    vec3 gold = vec3(1.16, 0.68, 0.17);
    vec3 color = mix(pit_brown, ochre, broad * 0.66 + directional_light * 0.20);
    color *= 0.38 + self_shadow * 0.46 + directional_light * 0.59;
    color = mix(color, pit_brown * 0.36, clamp(cavity * 0.78 + sidewall * 0.42, 0.0, 0.88));
    color += gold * folded_ridges * (0.72 + contact_flash * 0.36);
    color += vec3(0.76, 0.31, 0.055) * sidewall * (0.50 + directional_light * 0.43);
    color += mix(ochre, gold, hash_sand(floor(p * 10.0))) * falling * 0.91;
    color += ochre * cavity * contact_flash * 0.18;
    float alpha = density * 0.62 + folded_ridges * 0.41 + falling * 0.63
        + cavity * 0.34 + sidewall * 0.29;
    return vec4(max(color, vec3(0.0)), min(alpha * sand_envelope(), 0.65));
}

vec4 quicksand_mobile() {
    vec2 p = (sand_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float projectile = 1.0 - smoothstep(0.40, 0.87, length(vec2(along * 0.70, across * 1.23)));
    float tail = smoothstep(-1.07, -0.19, along) * (1.0 - smoothstep(-0.15, 0.33, along))
        * (1.0 - smoothstep(0.10, 0.60, abs(across)));
    float caster = 1.0 - smoothstep(0.42, 0.90, length(p * vec2(0.84, 1.14)));
    float barrier = (1.0 - smoothstep(0.62, 0.98, abs(p.x)))
        * (1.0 - smoothstep(0.65, 1.03, abs(p.y)))
        * (0.64 + fbm_sand(p * 4.3) * 0.36);
    float silhouette = (projectile + tail * 0.44) * projectile_mode
        + caster * caster_mode + barrier * barrier_mode;
    float broad = fbm_sand(p * 2.7 + vec2(-elapsed * 0.71, elapsed * 0.24));
    float density = smoothstep(0.29, 0.71, broad + silhouette * 0.28) * silhouette;
    float ridge = 1.0 - smoothstep(0.022, 0.080,
        abs(sin(length(p) * 22.0 + atan(p.y, p.x) * 2.0 + broad * 4.0)));
    ridge *= density;
    float grains = grain_particle(p, 8.0, 5.4) * silhouette;
    float light = clamp(0.35 - p.x * 0.34 - p.y * 0.26, 0.0, 1.0)
        * exp(-density * 1.31);
    vec3 color = mix(vec3(0.10, 0.031, 0.007), mix(vec3(0.55, 0.24, 0.04), tint, 0.43), broad);
    color *= 0.42 + light * 0.78;
    color += vec3(1.17, 0.68, 0.17) * (ridge * 0.52 + grains * 0.76);
    float alpha = (density * 0.62 + ridge * 0.26 + grains * 0.49 + tail * projectile_mode * 0.17)
        * smoothstep(0.0, 0.22, formation + travel) * (1.0 - dissipation);
    return vec4(color, alpha);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? quicksand_cell() : quicksand_mobile();
    float edge_width = effect_mode < 0.5 ? 0.16 : 0.050;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), sand_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - sand_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
