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
uniform vec3 tint : source_color = vec3(1.0, 0.24, 0.03);
varying vec2 meteor_uv;
varying vec2 world_position;

void vertex() {
    meteor_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_meteor(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p.yx + 45.32 + seed * 0.017);
    return fract(p.x * p.y);
}

float noise_meteor(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_meteor(i), hash_meteor(i + vec2(1.0, 0.0)), f.x),
        mix(hash_meteor(i + vec2(0.0, 1.0)), hash_meteor(i + vec2(1.0)), f.x), f.y);
}

float fbm_meteor(vec2 p) {
    float value = noise_meteor(p) * 0.54;
    p = p * 2.07 + vec2(11.7, 4.2);
    value += noise_meteor(p) * 0.29;
    p = p * 2.13 + vec2(3.1, 16.4);
    return value + noise_meteor(p) * 0.17;
}

float impact_envelope() {
    float warning = (formation * 0.08 + travel * 0.05) * (1.0 - step(0.001, contact));
    float fracture = smoothstep(0.0, 0.16, contact) * (1.0 - smoothstep(0.20, 0.44, contact));
    float eruption = smoothstep(0.16, 0.37, contact) * (1.0 - smoothstep(0.56, 0.81, contact));
    float ash = smoothstep(0.61, 0.80, contact) * (1.0 - smoothstep(0.91, 1.0, contact));
    return clamp(warning + fracture + eruption * 0.78 + ash * 0.36, 0.0, 1.0)
        * (1.0 - dissipation * 0.35);
}

vec4 rocky_core(vec2 p, float silhouette, float trail) {
    float broad = fbm_meteor(p * 2.25 + vec2(elapsed * 0.18, -elapsed * 0.24));
    float fine = fbm_meteor(p * 6.4 + vec2(-elapsed * 0.61, elapsed * 0.37));
    vec2 warp = vec2(fbm_meteor(p * 3.1 + vec2(4.2, elapsed * 0.31)),
        fbm_meteor(p.yx * 3.3 + vec2(9.6, -elapsed * 0.28))) - 0.5;
    vec2 q = p + warp * 0.11;
    float radius = length(q);
    float eroded = smoothstep(0.27, 0.69, broad + silhouette * 0.28) * silhouette;
    float fissure = 1.0 - smoothstep(0.025, 0.090,
        abs(sin(q.x * 10.0 + q.y * 6.3 + fine * 4.2)));
    fissure *= eroded * smoothstep(0.14, 0.68, radius);
    float molten_core = (1.0 - smoothstep(0.08, 0.39, radius)) * silhouette;
    float ash = smoothstep(0.65, 0.92, fbm_meteor((q - vec2(0.0, elapsed * 0.18)) * 5.1))
        * silhouette;
    float z = sqrt(max(0.015, 1.0 - min(radius * radius, 0.98)));
    vec3 normal = normalize(vec3(q, z));
    vec3 light_direction = normalize(vec3(-0.48, -0.66, 0.77));
    float directional_light = 0.16 + max(dot(normal, light_direction), 0.0) * 0.92;
    float self_shadow = exp(-(eroded * 0.92
        + fbm_meteor((q + vec2(-0.09, -0.12)) * 2.25) * silhouette * 0.62));
    vec3 coal = vec3(0.025, 0.010, 0.007);
    vec3 iron = vec3(0.26, 0.050, 0.021);
    vec3 lava = mix(vec3(1.22, 0.10, 0.008), tint * vec3(1.08, 0.87, 0.72), 0.46);
    vec3 hot = vec3(1.48, 0.78, 0.20);
    vec3 color = mix(coal, iron, broad * 0.63) * (0.34 + directional_light * 0.62);
    color *= 0.55 + self_shadow * 0.48;
    color += mix(lava, hot, fine) * fissure * (0.82 + contact_flash * 0.67);
    color += hot * molten_core * (0.34 + contact_flash * 0.38);
    color += vec3(0.22, 0.11, 0.07) * ash * 0.45;
    color += lava * trail * 0.57;
    float alpha = eroded * 0.88 + fissure * 0.25 + molten_core * 0.18 + ash * 0.20 + trail * 0.34;
    return vec4(color, alpha);
}

vec4 meteor_cell() {
    vec2 floor_p = (meteor_uv - vec2(0.5, 0.845)) * vec2(2.0, 6.1);
    float floor_radius = length(floor_p);
    float world_ember = fbm_meteor(world_position * vec2(1.21, 0.88)
        + vec2(-elapsed * 0.17, elapsed * 0.31) + seed * 0.014);
    float crater = exp(-dot(floor_p * vec2(0.73, 1.18), floor_p * vec2(0.73, 1.18)) * 1.75);
    float rim = 1.0 - smoothstep(0.030, 0.105, abs(floor_radius - 0.59));
    float cracks = 1.0 - smoothstep(0.020, 0.079,
        abs(sin(atan(floor_p.y, floor_p.x) * 7.0 + seed) * floor_radius));
    cracks *= smoothstep(0.20, 0.46, floor_radius) * (1.0 - smoothstep(0.58, 0.96, floor_radius));
    vec2 plume_p = (meteor_uv - vec2(0.5, 0.70)) * vec2(2.25, 2.65);
    float plume_noise = fbm_meteor(plume_p * vec2(1.8, 1.35)
        + world_position * 0.38 + vec2(0.0, elapsed * 0.61));
    float plume = smoothstep(0.38, 0.75, plume_noise)
        * (1.0 - smoothstep(0.30 + plume_noise * 0.16, 0.92,
            abs(plume_p.x) + max(plume_p.y, 0.0) * 0.17))
        * (1.0 - smoothstep(0.88, 1.37, abs(plume_p.y)));
    float plume_light = clamp(0.31 - plume_p.x * 0.29 - plume_p.y * 0.19, 0.0, 1.0)
        * exp(-plume * 1.43);
    plume = max(plume, smoothstep(0.38, 0.70, world_ember) * 0.52
        * (1.0 - smoothstep(0.74, 1.35, abs(plume_p.y))));
    vec2 core_p = (meteor_uv - vec2(0.5, 0.785)) * vec2(2.45, 3.45);
    float core_noise = fbm_meteor(core_p * 3.2 + world_position * 0.61);
    float core_shape = (1.0 - smoothstep(0.34 + core_noise * 0.13, 0.83, length(core_p)))
        * smoothstep(0.34, 0.67, core_noise + world_ember * 0.27);
    vec4 broken_core = rocky_core(core_p, core_shape, 0.0);
    vec3 color = mix(vec3(0.022, 0.010, 0.012), vec3(0.38, 0.068, 0.018), plume_noise)
        * plume * (0.40 + plume_light * 0.74);
    color += vec3(0.86, 0.11, 0.018) * plume * world_ember * 0.38;
    color += broken_core.rgb * 0.86;
    color += vec3(1.32, 0.17, 0.010) * crater * (0.36 + contact_flash * 0.32);
    color += vec3(1.42, 0.56, 0.08) * (rim * 0.35 + cracks * (0.62 + contact_flash));
    float alpha = plume * 0.58 + broken_core.a * 0.52 + crater * 0.24
        + rim * 0.15 + cracks * 0.42;
    return vec4(color, min(alpha * impact_envelope(), 0.65));
}

vec4 meteor_mobile() {
    vec2 p = (meteor_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float projectile = 1.0 - smoothstep(0.42, 0.84, length(vec2(along * 0.78, across * 1.16)));
    float trail = smoothstep(-1.08, -0.18, along) * (1.0 - smoothstep(-0.16, 0.31, along))
        * (1.0 - smoothstep(0.10, 0.58, abs(across)));
    trail *= projectile_mode * (0.55 + travel * 0.45);
    float caster = 1.0 - smoothstep(0.45, 0.88, length(p * vec2(0.92, 1.08)));
    float barrier = (1.0 - smoothstep(0.62, 0.97, abs(p.x)))
        * (1.0 - smoothstep(0.64, 1.02, abs(p.y)))
        * (0.65 + fbm_meteor(p * 4.1) * 0.35);
    float silhouette = projectile * projectile_mode + caster * caster_mode + barrier * barrier_mode;
    vec4 result = rocky_core(p, silhouette, trail);
    result.a *= smoothstep(0.0, 0.22, formation + travel) * (1.0 - dissipation);
    return result;
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? meteor_cell() : meteor_mobile();
    float edge_width = effect_mode < 0.5 ? 0.16 : 0.050;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), meteor_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - meteor_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
