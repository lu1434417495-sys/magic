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
uniform vec3 tint : source_color = vec3(0.16, 0.31, 0.58);
varying vec2 null_uv;
varying vec2 world_position;

void vertex() {
    null_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_null(vec2 p) {
    p = fract(p * vec2(193.79, 349.31));
    p += dot(p, p.yx + 29.17 + seed * 0.027);
    return fract(p.x * p.y);
}

float noise_null(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_null(i), hash_null(i + vec2(1.0, 0.0)), f.x),
        mix(hash_null(i + vec2(0.0, 1.0)), hash_null(i + vec2(1.0)), f.x), f.y);
}

float fbm_null(vec2 p) {
    float value = noise_null(p) * 0.56;
    p = p * 2.12 + vec2(8.9, 15.2);
    value += noise_null(p) * 0.28;
    p = p * 2.18 + vec2(19.1, 3.1);
    return value + noise_null(p) * 0.16;
}

float fractured_rune(vec2 p, float phase) {
    float radius = length(p);
    float angle = atan(p.y, p.x);
    float ring = 1.0 - smoothstep(0.015, 0.052,
        abs(radius - (0.43 + sin(angle * 5.0 + phase) * 0.045)));
    float angular_segment = smoothstep(0.38, 0.69,
        noise_null(vec2(floor((angle + phase) * 6.1), floor(radius * 9.0))));
    float ticks = 1.0 - smoothstep(0.013, 0.046,
        abs(sin(angle * 7.0 + phase) * radius));
    ticks *= smoothstep(0.29, 0.41, radius) * (1.0 - smoothstep(0.48, 0.65, radius));
    return ring * angular_segment + ticks * angular_segment * 0.57;
}

float null_envelope() {
    float clamp_in = smoothstep(0.0, 0.12, contact);
    float unwind = 1.0 - smoothstep(0.70, 1.0, contact);
    return clamp_in * unwind * (1.0 - dissipation * 0.38);
}

vec4 null_cell() {
    vec2 p = (null_uv - vec2(0.5, 0.64)) * vec2(2.12, 2.45);
    float inward = smoothstep(0.0, 0.58, contact);
    float radius = length(p);
    float angle = atan(p.y, p.x);
    vec2 polar_flow = vec2(radius * 4.3 + elapsed * 0.38 + inward * 1.2,
        angle * 1.56 - elapsed * 0.31);
    float turbulence = fbm_null(polar_flow + world_position * 0.39);
    float fine = fbm_null(polar_flow * 2.13 + vec2(7.4, 2.8) - world_position * 0.25);
    vec2 warp = vec2(fbm_null(p * 2.2 + elapsed * 0.11),
        fbm_null(p.yx * 2.5 - elapsed * 0.13 + 8.2)) - 0.5;
    vec2 q = p + warp * vec2(0.15, 0.11);
    float bank = 1.0 - smoothstep(0.42 + turbulence * 0.12, 1.07,
        length(q * vec2(0.84, 1.11)));
    float absorption = (1.0 - smoothstep(0.09, 0.52, length(q))) * bank;
    float broken_flow = 1.0 - smoothstep(0.018, 0.069,
        abs(sin(angle * 6.0 + radius * 19.0 - inward * 4.2)));
    broken_flow *= smoothstep(0.21, 0.72, radius) * bank;
    broken_flow *= smoothstep(0.33, 0.68,
        noise_null(vec2(floor(angle * 6.0), floor(radius * 11.0) + seed)));
    float runes = fractured_rune(q * mix(1.0, 1.38, inward), 1.2 + inward * 2.4)
        + fractured_rune(q.yx * mix(1.0, 1.56, inward), 5.1 - inward * 1.7) * 0.66;

    vec2 foot_p = (null_uv - vec2(0.5, 0.845)) * vec2(2.12, 6.25);
    float bind_ring = 1.0 - smoothstep(0.018, 0.065,
        abs(length(foot_p * vec2(0.84, 1.18)) - mix(0.72, 0.34, inward)));
    float bind_hooks = 1.0 - smoothstep(0.014, 0.051,
        abs(sin(atan(foot_p.y, foot_p.x) * 6.0
            + length(foot_p) * 11.0 + inward * 2.8)));
    bind_hooks *= smoothstep(0.17, 0.34, length(foot_p))
        * (1.0 - smoothstep(0.38, 0.73, length(foot_p)));
    float bind = max(bind_ring, bind_hooks * 0.74);

    float forward_density = fbm_null((q + vec2(-0.07, -0.08)) * 2.4 + polar_flow * 0.17);
    float self_shadow = exp(-(bank * 1.62 + forward_density * bank * 0.72));
    float light = clamp(0.24 - q.x * 0.31 - q.y * 0.29, 0.0, 1.0);
    vec3 void_blue = vec3(0.004, 0.012, 0.045);
    vec3 deep_blue = mix(vec3(0.035, 0.12, 0.31), tint * vec3(0.55, 0.67, 0.91), 0.40);
    vec3 cyan = vec3(0.06, 0.71, 0.91);
    vec3 violet = vec3(0.55, 0.16, 0.86);
    vec3 color = mix(void_blue, deep_blue, turbulence * 0.51 + bank * 0.17);
    color *= 0.28 + self_shadow * 0.43 + light * 0.39;
    color -= absorption * vec3(0.030, 0.035, 0.070);
    color += mix(cyan, violet, fine) * runes * (0.65 + contact_flash * 0.37);
    color += mix(violet, cyan, turbulence) * broken_flow * 0.49;
    color += mix(deep_blue, cyan, contact_flash) * bind * (0.47 + contact_flash * 0.32);
    float alpha = bank * 0.40 + absorption * 0.20 + broken_flow * 0.31
        + runes * 0.49 + bind * 0.46;
    return vec4(max(color, vec3(0.0)), min(alpha * null_envelope(), 0.61));
}

vec4 null_mobile() {
    vec2 p = (null_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent_axis = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent_axis);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float parcel = 1.0 - smoothstep(0.41, 0.88,
        length(vec2(along * 0.74, across * 1.18)));
    float tail = smoothstep(-1.04, -0.20, along)
        * (1.0 - smoothstep(-0.14, 0.32, along))
        * (1.0 - smoothstep(0.11, 0.56, abs(across)));
    float caster_vortex = 1.0 - smoothstep(0.43, 0.91,
        length(p * vec2(0.84, 1.12)));
    float barrier_fracture = (1.0 - smoothstep(0.61, 0.97, abs(p.x)))
        * (1.0 - smoothstep(0.58, 1.02, abs(p.y)))
        * (0.68 + noise_null(p * 4.3 - elapsed * 0.21) * 0.32);
    float silhouette = (parcel + tail * 0.40) * projectile_mode
        + caster_vortex * caster_mode + barrier_fracture * barrier_mode;
    float radius = length(p);
    float angle = atan(p.y, p.x);
    float turbulence = fbm_null(vec2(radius * 4.5 + elapsed * 0.37,
        angle * 1.6 - elapsed * 0.29));
    float bank = smoothstep(0.28, 0.72, turbulence + silhouette * 0.27) * silhouette;
    float runes = fractured_rune(p, 1.7 + elapsed * 0.19) * silhouette;
    float absorption = (1.0 - smoothstep(0.08, 0.48, radius)) * silhouette;
    float light = clamp(0.24 - p.x * 0.31 - p.y * 0.29, 0.0, 1.0)
        * exp(-bank * 1.55);
    vec3 color = mix(vec3(0.004, 0.012, 0.045),
        mix(vec3(0.035, 0.12, 0.31), tint * vec3(0.55, 0.67, 0.91), 0.40), turbulence);
    color *= 0.27 + light * 0.61;
    color -= absorption * vec3(0.026, 0.031, 0.063);
    color += mix(vec3(0.06, 0.71, 0.91), vec3(0.55, 0.16, 0.86), turbulence)
        * runes * 0.76;
    float fade = smoothstep(0.0, 0.22, formation + travel) * (1.0 - dissipation);
    float alpha = bank * 0.43 + absorption * 0.20 + runes * 0.52
        + tail * projectile_mode * 0.10;
    return vec4(max(color, vec3(0.0)), alpha * fade);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? null_cell() : null_mobile();
    if (effect_mode < 0.5) {
        float contour = fbm_null(world_position * 2.25
            + vec2(elapsed * 0.08, -elapsed * 0.11) + seed * 0.013);
        vec2 volume_p = (null_uv - vec2(0.5, 0.64)) * vec2(2.12, 2.45);
        float volume_mask = 1.0 - smoothstep(0.51 + contour * 0.10, 1.03,
            length(volume_p * vec2(0.83, 1.08)));
        vec2 ground_p = (null_uv - vec2(0.5, 0.845)) * vec2(2.12, 6.25);
        float ground_mask = 1.0 - smoothstep(0.60, 1.03, length(ground_p));
        result.a *= max(volume_mask, ground_mask);
    }
    float edge_width = effect_mode < 0.5 ? 0.15 : 0.052;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), null_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - null_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
