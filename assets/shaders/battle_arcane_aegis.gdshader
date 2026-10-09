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
uniform vec3 tint : source_color = vec3(0.66, 0.43, 0.94);
varying vec2 aegis_uv;
varying vec2 world_position;

void vertex() {
    aegis_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_aegis(vec2 p) {
    p = fract(p * vec2(241.37, 157.93));
    p += dot(p, p.yx + 39.17 + seed * 0.021);
    return fract(p.x * p.y);
}

float noise_aegis(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_aegis(i), hash_aegis(i + vec2(1.0, 0.0)), f.x),
        mix(hash_aegis(i + vec2(0.0, 1.0)), hash_aegis(i + vec2(1.0)), f.x), f.y);
}

float fbm_aegis(vec2 p) {
    float value = noise_aegis(p) * 0.53;
    p = p * 2.08 + vec2(9.4, 3.7);
    value += noise_aegis(p) * 0.30;
    p = p * 2.18 + vec2(3.5, 16.1);
    return value + noise_aegis(p) * 0.17;
}

float aegis_envelope() {
    float arrival = contact_flash * 0.65;
    float shelter = smoothstep(0.0, 0.19, contact)
        * (1.0 - smoothstep(0.48, 0.77, contact));
    float release = smoothstep(0.53, 0.72, contact)
        * (1.0 - smoothstep(0.88, 1.0, contact));
    return clamp(arrival + shelter + release * 0.38, 0.0, 1.0)
        * (1.0 - dissipation * 0.43);
}

float rising_glyph(vec2 p, float salt, float rise) {
    vec2 cell = floor(p * vec2(5.0, 3.7) + vec2(salt, rise * 3.4));
    vec2 local = fract(p * vec2(5.0, 3.7) + vec2(salt, rise * 3.4)) - 0.5;
    float select = step(0.63, hash_aegis(cell + salt));
    float stem = 1.0 - smoothstep(0.035, 0.105, abs(local.x + local.y * 0.16));
    float crown = 1.0 - smoothstep(0.032, 0.096,
        min(abs(local.y + 0.20), abs(local.x - local.y - 0.12)));
    float frame = (1.0 - smoothstep(0.025, 0.082,
        abs(max(abs(local.x), abs(local.y)) - 0.36))) * 0.58;
    return max(max(stem, crown), frame) * select;
}

vec4 aegis_cell() {
    vec2 p = (aegis_uv - vec2(0.5, 0.69)) * vec2(2.16, 2.56);
    float grain = fbm_aegis(world_position * vec2(1.18, 0.91)
        + vec2(elapsed * 0.11, seed * 0.013));
    vec2 dome_p = p * vec2(0.83, 1.06);
    float dome_radius = length(dome_p - vec2(0.0, 0.26));
    float dome_noise = (noise_aegis(vec2(atan(dome_p.y, dome_p.x) * 4.1,
        elapsed * 0.18 + seed)) - 0.5) * 0.09;
    float shell = 1.0 - smoothstep(0.032, 0.112,
        abs(dome_radius - 0.71 - dome_noise));
    shell *= 1.0 - smoothstep(0.40, 0.83, dome_p.y);
    float veil = (1.0 - smoothstep(0.59, 0.87, dome_radius - dome_noise))
        * (1.0 - smoothstep(0.34, 0.91, dome_p.y));
    veil *= smoothstep(0.31, 0.72, grain) * 0.42;

    float rise = contact * 0.86 + elapsed * 0.08;
    float glyphs = rising_glyph(p + vec2(0.0, rise * 0.14), 2.4, rise)
        + rising_glyph(p * vec2(1.11, 0.94) + vec2(0.17, rise * 0.19), 7.8, rise + 0.31);
    glyphs = min(glyphs, 1.0) * (1.0 - smoothstep(0.58, 1.04, length(p)));
    glyphs *= smoothstep(0.06, 0.31, contact + contact_flash * 0.10);

    vec2 floor_p = (aegis_uv - vec2(0.5, 0.845)) * vec2(2.02, 6.05);
    float reflection = exp(-dot(floor_p * vec2(0.72, 1.19),
        floor_p * vec2(0.72, 1.19)) * 1.55);
    float reflected_script = 1.0 - smoothstep(0.022, 0.082,
        abs(sin(floor_p.x * 7.1 - floor_p.y * 3.8 + grain * 3.9)));
    reflected_script *= reflection * smoothstep(0.12, 0.67, length(floor_p));

    float pearl_light = clamp(0.59 - p.x * 0.28 - p.y * 0.25, 0.0, 1.0);
    float self_shadow = exp(-(veil * 1.27 + shell * 0.38));
    vec3 dusk = vec3(0.055, 0.035, 0.15);
    vec3 violet = mix(vec3(0.38, 0.20, 0.75), tint, 0.62);
    vec3 silver = vec3(0.91, 0.94, 1.14);
    vec3 color = dusk * veil * 0.48;
    color += violet * veil * (0.43 + pearl_light * 0.41);
    color += mix(violet, silver, pearl_light) * shell * (0.55 + self_shadow * 0.49);
    color += silver * glyphs * (0.48 + contact_flash * 0.42);
    color += mix(vec3(0.20, 0.13, 0.47), silver, grain)
        * (reflection * 0.13 + reflected_script * 0.37);
    float alpha = veil * 0.30 + shell * 0.55 + glyphs * 0.43
        + reflection * 0.12 + reflected_script * 0.28;
    return vec4(color, min(alpha * aegis_envelope(), 0.61));
}

vec4 aegis_mobile() {
    vec2 p = (aegis_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float sigil_dart = (1.0 - smoothstep(0.11, 0.43,
        abs(across) + max(-along, 0.0) * 0.21))
        * (1.0 - smoothstep(0.48, 1.08, abs(along)));
    float lifted_script = rising_glyph(p + vec2(0.0, elapsed * 0.16), 4.1,
        formation + elapsed * 0.06)
        * (1.0 - smoothstep(0.48, 1.02, length(p)));
    float barrier_shell = 1.0 - smoothstep(0.032, 0.116,
        abs(length(p * vec2(0.79, 1.08)) - 0.67
            - (noise_aegis(vec2(atan(p.y, p.x) * 3.8, elapsed * 0.17)) - 0.5) * 0.08));
    barrier_shell *= 1.0 - smoothstep(0.54, 0.92, p.y);
    float silhouette = sigil_dart * projectile_mode + lifted_script * caster_mode
        + barrier_shell * barrier_mode;
    float shimmer = 1.0 - smoothstep(0.025, 0.090,
        abs(sin(p.x * 7.2 + p.y * 4.6 + noise_aegis(p * 3.2) * 3.6)));
    shimmer *= silhouette;
    float light = clamp(0.57 - p.x * 0.27 - p.y * 0.25, 0.0, 1.0);
    vec3 color = mix(vec3(0.10, 0.06, 0.26), mix(vec3(0.43, 0.25, 0.79), tint, 0.58),
        noise_aegis(p * 3.8));
    color *= 0.51 + light * 0.62;
    color += vec3(0.91, 0.94, 1.14) * shimmer * (0.53 + contact_flash * 0.34);
    float alpha = (silhouette * 0.55 + shimmer * 0.34)
        * smoothstep(0.0, 0.22, formation + travel) * (1.0 - dissipation);
    return vec4(color, alpha);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? aegis_cell() : aegis_mobile();
    float edge_width = effect_mode < 0.5 ? 0.15 : 0.052;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), aegis_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - aegis_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
