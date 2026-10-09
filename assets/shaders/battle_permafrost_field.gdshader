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
uniform vec3 tint : source_color = vec3(0.31, 0.76, 0.92);
varying vec2 permafrost_uv;
varying vec2 world_position;

void vertex() {
    permafrost_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_permafrost(vec2 p) {
    p = fract(p * vec2(193.17, 421.61));
    p += dot(p, p.yx + 31.73 + seed * 0.023);
    return fract(p.x * p.y);
}

float noise_permafrost(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_permafrost(i), hash_permafrost(i + vec2(1.0, 0.0)), f.x),
        mix(hash_permafrost(i + vec2(0.0, 1.0)), hash_permafrost(i + vec2(1.0)), f.x), f.y);
}

float fbm_permafrost(vec2 p) {
    float value = noise_permafrost(p) * 0.54;
    p = p * 2.11 + vec2(10.7, 4.1);
    value += noise_permafrost(p) * 0.29;
    p = p * 2.21 + vec2(3.2, 15.6);
    return value + noise_permafrost(p) * 0.17;
}

float frost_envelope() {
    float pulse = contact_flash * 0.70;
    float lift = smoothstep(0.0, 0.19, contact)
        * (1.0 - smoothstep(0.38, 0.65, contact));
    float settle = smoothstep(0.31, 0.52, contact)
        * (1.0 - smoothstep(0.79, 1.0, contact));
    return clamp(pulse + lift + settle * 0.54, 0.0, 1.0)
        * (1.0 - dissipation * 0.48);
}

float ice_spire(vec2 p, vec2 base, float height, float width, float lean, float salt) {
    vec2 q = p - base;
    q.x -= q.y * lean;
    float vertical = smoothstep(-height, -height * 0.78, q.y)
        * (1.0 - smoothstep(-height * 0.08, 0.05, q.y));
    float taper = width * clamp(1.0 + q.y / max(height, 0.001), 0.08, 1.0);
    float body = 1.0 - smoothstep(taper * 0.68, taper, abs(q.x));
    float chipped = smoothstep(0.22, 0.67,
        noise_permafrost(q * vec2(9.0, 5.0) + salt));
    return vertical * body * (0.61 + chipped * 0.39);
}

vec4 permafrost_cell() {
    vec2 ground_p = (permafrost_uv - vec2(0.5, 0.84)) * vec2(2.10, 5.85);
    float radius = length(ground_p);
    float polar = atan(ground_p.y, ground_p.x);
    float grain = fbm_permafrost(world_position * vec2(1.16, 0.89)
        + vec2(-elapsed * 0.13, seed * 0.014));
    float pulse_radius = mix(0.08, 0.97, smoothstep(0.0, 0.73, contact));
    float ice_pulse = 1.0 - smoothstep(0.038, 0.128,
        abs(radius - pulse_radius - (grain - 0.5) * 0.11));
    ice_pulse *= smoothstep(0.22, 0.64,
        noise_permafrost(vec2(polar * 4.2, radius * 9.0 + seed)));

    float ground_glaze = exp(-dot(ground_p * vec2(0.72, 1.23),
        ground_p * vec2(0.72, 1.23)) * 1.39);
    float ice_veins = 1.0 - smoothstep(0.020, 0.077,
        abs(sin(ground_p.x * 8.1 + ground_p.y * 6.2 + grain * 4.5)));
    ice_veins *= ground_glaze * smoothstep(0.11, 0.78, radius);

    vec2 spire_p = (permafrost_uv - vec2(0.5, 0.83)) * vec2(2.16, 2.55);
    float spire_a = ice_spire(spire_p, vec2(-0.48, 0.02), 0.87, 0.20, -0.13, 2.1);
    float spire_b = ice_spire(spire_p, vec2(-0.12, 0.04), 1.15, 0.25, 0.06, 5.7);
    float spire_c = ice_spire(spire_p, vec2(0.28, 0.03), 0.96, 0.22, 0.15, 9.3);
    float spire_d = ice_spire(spire_p, vec2(0.53, 0.08), 0.66, 0.17, -0.08, 13.4);
    float spires = min(spire_a + spire_b + spire_c + spire_d, 1.0);
    float spire_growth = smoothstep(0.02, 0.26, contact)
        * (1.0 - smoothstep(0.60, 0.91, contact));
    spires *= max(contact_flash * 0.65, spire_growth);

    vec2 fog_p = (permafrost_uv - vec2(0.5, 0.71)) * vec2(2.06, 2.25);
    float fog_noise = fbm_permafrost(fog_p * vec2(1.75, 2.4)
        + world_position * 0.34 + vec2(elapsed * 0.16, elapsed * 0.41));
    float fog_bank = smoothstep(0.33, 0.70, fog_noise)
        * (1.0 - smoothstep(0.48 + fog_noise * 0.18, 1.08, abs(fog_p.x)))
        * (1.0 - smoothstep(0.47, 1.26, abs(fog_p.y)));
    float descent = smoothstep(0.16, 0.43, contact)
        * (1.0 - smoothstep(0.74, 0.99, contact));
    fog_bank *= descent;

    float backlight = clamp(0.58 - spire_p.x * 0.28 - spire_p.y * 0.34, 0.0, 1.0);
    float facet = 1.0 - smoothstep(0.022, 0.083,
        abs(sin(spire_p.x * 9.4 - spire_p.y * 4.8 + grain * 3.8)));
    facet *= spires;
    vec3 abyss = vec3(0.018, 0.12, 0.22);
    vec3 ice_blue = mix(vec3(0.10, 0.55, 0.80), tint, 0.61);
    vec3 rim_white = vec3(0.88, 1.12, 1.24);
    vec3 color = abyss * ground_glaze * 0.51;
    color += ice_blue * (ice_pulse * 0.78 + ice_veins * 0.38);
    color += mix(ice_blue, rim_white, backlight) * spires * (0.46 + backlight * 0.58);
    color += rim_white * facet * (0.35 + contact_flash * 0.54);
    color += mix(vec3(0.10, 0.28, 0.42), vec3(0.55, 0.87, 0.96), fog_noise)
        * fog_bank * 0.44;
    float alpha = ground_glaze * 0.12 + ice_pulse * 0.50 + ice_veins * 0.29
        + spires * 0.72 + facet * 0.24 + fog_bank * 0.31;
    return vec4(color, min(alpha * frost_envelope(), 0.70));
}

vec4 permafrost_mobile() {
    vec2 p = (permafrost_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float needle = (1.0 - smoothstep(0.10, 0.41,
        abs(across) + max(-along, 0.0) * 0.25))
        * (1.0 - smoothstep(0.48, 1.10, abs(along)));
    float caster_frost = (1.0 - smoothstep(0.38, 0.94, length(p * vec2(0.84, 1.17))))
        * smoothstep(0.26, 0.69, noise_permafrost(p * 4.6 - elapsed * 0.19));
    float rim = (1.0 - smoothstep(0.035, 0.122,
        abs(length(p * vec2(0.75, 1.07)) - 0.68)))
        * smoothstep(0.22, 0.68, noise_permafrost(vec2(atan(p.y, p.x) * 3.8, seed)));
    float silhouette = needle * projectile_mode + caster_frost * caster_mode + rim * barrier_mode;
    float facet = 1.0 - smoothstep(0.025, 0.088,
        abs(sin(p.x * 8.7 - p.y * 5.2 + noise_permafrost(p * 3.2) * 4.0)));
    facet *= silhouette;
    vec3 color = mix(vec3(0.02, 0.15, 0.27), mix(vec3(0.13, 0.61, 0.84), tint, 0.55),
        noise_permafrost(p * 4.1));
    color += vec3(0.85, 1.10, 1.22) * facet * (0.46 + contact_flash * 0.42);
    float alpha = (silhouette * 0.60 + facet * 0.34)
        * smoothstep(0.0, 0.23, formation + travel) * (1.0 - dissipation);
    return vec4(color, alpha);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? permafrost_cell() : permafrost_mobile();
    float edge_width = effect_mode < 0.5 ? 0.15 : 0.052;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), permafrost_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - permafrost_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
