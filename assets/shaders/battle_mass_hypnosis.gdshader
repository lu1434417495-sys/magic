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
uniform vec3 tint : source_color = vec3(0.43, 0.24, 0.76);
varying vec2 hypnosis_uv;
varying vec2 world_position;

void vertex() {
    hypnosis_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_hypnosis(vec2 p) {
    p = fract(p * vec2(229.17, 307.61));
    p += dot(p, p.yx + 23.49 + seed * 0.021);
    return fract(p.x * p.y);
}

float noise_hypnosis(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_hypnosis(i), hash_hypnosis(i + vec2(1.0, 0.0)), f.x),
        mix(hash_hypnosis(i + vec2(0.0, 1.0)), hash_hypnosis(i + vec2(1.0)), f.x), f.y);
}

float fbm_hypnosis(vec2 p) {
    float value = noise_hypnosis(p) * 0.55;
    p = p * 2.07 + vec2(12.6, 4.2);
    value += noise_hypnosis(p) * 0.29;
    p = p * 2.13 + vec2(3.5, 18.4);
    return value + noise_hypnosis(p) * 0.16;
}

float dream_ribbon(vec2 p, float phase, float direction_sign, float thickness) {
    float vertical_motion = elapsed * 0.34 * direction_sign;
    float center = sin((p.y + vertical_motion) * 4.3 + phase) * 0.27
        + sin((p.y - vertical_motion) * 8.7 - phase * 1.41) * 0.065;
    float band = 1.0 - smoothstep(thickness, thickness + 0.072,
        abs(p.x - center));
    float core = 1.0 - smoothstep(thickness * 0.23, thickness * 0.56,
        abs(p.x - center));
    float taper = 1.0 - smoothstep(0.44, 1.06, abs(p.y));
    float broken = 0.49 + 0.51 * smoothstep(0.30, 0.67,
        noise_hypnosis(vec2(p.y * 4.8 + vertical_motion, phase + seed * 0.01)));
    return (band * 0.72 + core * 0.28) * taper * broken;
}

float soft_spots(vec2 p, float scale, float salt) {
    vec2 grid_position = p * scale + vec2(salt, elapsed * 0.21 * sign(salt - 5.0));
    vec2 cell = floor(grid_position);
    vec2 local = fract(grid_position) - 0.5;
    float random_value = hash_hypnosis(cell + salt);
    local += vec2(sin(elapsed * 0.47 + random_value * 6.28318),
        cos(elapsed * 0.39 + random_value * 5.12)) * 0.10;
    float spot = 1.0 - smoothstep(0.08, 0.30, length(local));
    return spot * smoothstep(0.70, 0.91, random_value);
}

float hypnosis_envelope() {
    float arrive = smoothstep(0.0, 0.14, contact);
    float release = 1.0 - smoothstep(0.72, 1.0, contact);
    return arrive * release * (1.0 - dissipation * 0.38);
}

vec4 hypnosis_cell() {
    vec2 p = (hypnosis_uv - vec2(0.5, 0.60)) * vec2(2.13, 2.23);
    vec2 world_flow = world_position * vec2(0.62, 0.77);
    vec2 q = p;
    q.x += (fbm_hypnosis(p * 1.8 + world_flow + elapsed * 0.09) - 0.5) * 0.13;
    float ribbon_a = dream_ribbon(q + vec2(0.22, 0.0), 1.4, 1.0, 0.034);
    float ribbon_b = dream_ribbon(q - vec2(0.20, 0.0), 4.8, -1.0, 0.030);
    float ribbon_c = dream_ribbon(q * vec2(1.06, 0.94), 8.1, 1.0, 0.021) * 0.68;
    float ribbons = ribbon_a + ribbon_b + ribbon_c;
    float haze_noise = fbm_hypnosis(q * 2.0 - world_flow * 0.31
        + vec2(elapsed * 0.10, -elapsed * 0.07));
    float haze = smoothstep(0.30, 0.72, haze_noise)
        * (1.0 - smoothstep(0.48, 1.08, length(q * vec2(0.84, 1.03))));
    float spots = soft_spots(q, 4.4, 2.8) + soft_spots(q * vec2(1.13, 0.92), 5.8, 8.7) * 0.66;
    spots *= 1.0 - smoothstep(0.42, 1.11, length(q));

    vec2 foot_p = (hypnosis_uv - vec2(0.5, 0.845)) * vec2(2.12, 6.25);
    float bind_ring = 1.0 - smoothstep(0.018, 0.066,
        abs(length(foot_p * vec2(0.82, 1.18)) - mix(0.67, 0.38, contact)));
    float bind_strands = 1.0 - smoothstep(0.016, 0.055,
        abs(sin(atan(foot_p.y, foot_p.x) * 5.0
            + length(foot_p) * 8.0 - contact * 3.1)));
    bind_strands *= smoothstep(0.18, 0.36, length(foot_p))
        * (1.0 - smoothstep(0.42, 0.78, length(foot_p)));
    float bind = max(bind_ring, bind_strands * 0.71);

    float self_shadow = exp(-(haze * 1.31 + ribbons * 0.69));
    float light = clamp(0.31 - q.x * 0.30 - q.y * 0.27, 0.0, 1.0);
    vec3 midnight = vec3(0.045, 0.025, 0.16);
    vec3 indigo = mix(vec3(0.24, 0.13, 0.65), tint, 0.49);
    vec3 orchid = vec3(0.68, 0.29, 0.91);
    vec3 warm_gold = vec3(1.05, 0.69, 0.22);
    vec3 color = mix(midnight, indigo, haze_noise * 0.61 + haze * 0.18);
    color *= 0.43 + self_shadow * 0.38 + light * 0.43;
    color += mix(indigo, orchid, ribbon_a) * ribbons * 0.78;
    color += warm_gold * (ribbon_b * 0.31 + spots * 0.63);
    color += mix(orchid, warm_gold, contact_flash) * bind * (0.52 + contact_flash * 0.30);
    color += orchid * haze * 0.17;
    float alpha = haze * 0.28 + ribbons * 0.57 + spots * 0.30 + bind * 0.48;
    return vec4(color, min(alpha * hypnosis_envelope(), 0.62));
}

vec4 hypnosis_mobile() {
    vec2 p = (hypnosis_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent_axis = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent_axis);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float parcel = 1.0 - smoothstep(0.41, 0.88,
        length(vec2(along * 0.73, across * 1.20)));
    float tail = smoothstep(-1.03, -0.20, along)
        * (1.0 - smoothstep(-0.14, 0.31, along))
        * (1.0 - smoothstep(0.11, 0.56, abs(across)));
    float caster_dream = 1.0 - smoothstep(0.43, 0.91,
        length(p * vec2(0.84, 1.12)));
    float barrier_ribbons = (1.0 - smoothstep(0.61, 0.97, abs(p.x)))
        * (1.0 - smoothstep(0.58, 1.02, abs(p.y)))
        * (0.69 + noise_hypnosis(p * 4.1 + elapsed * 0.22) * 0.31);
    float silhouette = (parcel + tail * 0.43) * projectile_mode
        + caster_dream * caster_mode + barrier_ribbons * barrier_mode;
    float ribbons = (dream_ribbon(p, 1.8, 1.0, 0.036)
        + dream_ribbon(p.yx, 5.7, -1.0, 0.029) * 0.68) * silhouette;
    float spots = (soft_spots(p, 4.7, 2.6) + soft_spots(p, 6.0, 8.8) * 0.61)
        * silhouette;
    float haze = smoothstep(0.29, 0.72,
        fbm_hypnosis(p * 2.2 + world_position * 0.22 + elapsed * 0.08)) * silhouette;
    float light = clamp(0.31 - p.x * 0.30 - p.y * 0.27, 0.0, 1.0)
        * exp(-haze * 1.26);
    vec3 color = mix(vec3(0.045, 0.025, 0.16), mix(vec3(0.24, 0.13, 0.65), tint, 0.49), haze);
    color *= 0.43 + light * 0.70;
    color += vec3(0.68, 0.29, 0.91) * ribbons * 0.74;
    color += vec3(1.05, 0.69, 0.22) * spots * 0.58;
    float fade = smoothstep(0.0, 0.22, formation + travel) * (1.0 - dissipation);
    float alpha = haze * 0.35 + ribbons * 0.60 + spots * 0.28 + tail * projectile_mode * 0.10;
    return vec4(color, alpha * fade);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? hypnosis_cell() : hypnosis_mobile();
    if (effect_mode < 0.5) {
        float contour = fbm_hypnosis(world_position * 2.18
            + vec2(elapsed * 0.10, -elapsed * 0.08) + seed * 0.012);
        vec2 volume_p = (hypnosis_uv - vec2(0.5, 0.60)) * vec2(2.13, 2.23);
        float volume_mask = 1.0 - smoothstep(0.52 + contour * 0.10, 1.04,
            length(volume_p * vec2(0.82, 1.02)));
        vec2 ground_p = (hypnosis_uv - vec2(0.5, 0.845)) * vec2(2.12, 6.25);
        float ground_mask = 1.0 - smoothstep(0.60, 1.03, length(ground_p));
        result.a *= max(volume_mask, ground_mask);
    }
    float edge_width = effect_mode < 0.5 ? 0.15 : 0.052;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), hypnosis_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - hypnosis_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
