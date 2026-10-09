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
uniform vec3 tint : source_color = vec3(0.72, 0.30, 0.68);
varying vec2 dust_uv;
varying vec2 world_position;

void vertex() {
    dust_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_dust(vec2 p) {
    p = fract(p * vec2(183.17, 327.71));
    p += dot(p, p.yx + 31.43 + seed * 0.019);
    return fract(p.x * p.y);
}

float noise_dust(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_dust(i), hash_dust(i + vec2(1.0, 0.0)), f.x),
        mix(hash_dust(i + vec2(0.0, 1.0)), hash_dust(i + vec2(1.0)), f.x), f.y);
}

float fbm_dust(vec2 p) {
    float value = noise_dust(p) * 0.55;
    p = p * 2.08 + vec2(7.4, 13.1);
    value += noise_dust(p) * 0.29;
    p = p * 2.14 + vec2(18.2, 3.7);
    return value + noise_dust(p) * 0.16;
}

float contact_envelope() {
    float bloom = smoothstep(0.0, 0.15, contact);
    float settle = 1.0 - smoothstep(0.70, 1.0, contact);
    return bloom * settle * (1.0 - dissipation * 0.42);
}

float falling_specks(vec2 p, float scale, float speed, float salt) {
    vec2 grid_position = vec2(p.x * scale + salt,
        p.y * scale - elapsed * speed + salt * 1.73);
    vec2 cell = floor(grid_position);
    vec2 local = fract(grid_position) - 0.5;
    float random_value = hash_dust(cell + vec2(salt, seed * 0.013));
    local.x += sin(elapsed * (0.61 + random_value * 0.74)
        + random_value * 6.28318) * 0.19;
    local.y *= 0.72 + random_value * 0.66;
    float mote = 1.0 - smoothstep(0.035, 0.105,
        length(local * vec2(1.0, 1.48)));
    float sparse = smoothstep(0.68, 0.92, random_value);
    return mote * sparse;
}

vec4 sleep_cell() {
    vec2 p = (dust_uv - vec2(0.5, 0.69)) * vec2(2.10, 2.70);
    vec2 world_flow = world_position * vec2(0.73, 0.51);
    float drift = elapsed * 0.17;
    vec2 warp = vec2(fbm_dust(p * 1.72 + world_flow + vec2(drift, 2.4)),
        fbm_dust(p.yx * 1.93 - world_flow + vec2(9.1, -drift))) - 0.5;
    vec2 q = p + warp * vec2(0.23, 0.13);
    float bank_noise = fbm_dust(q * 2.1 + world_flow - vec2(drift * 0.45, 0.0));
    float low_bank = 1.0 - smoothstep(0.44 + bank_noise * 0.12, 1.02,
        length(q * vec2(0.78, 1.55)));
    low_bank *= 1.0 - smoothstep(0.38, 1.02, abs(q.y + 0.23));
    float trailing_bank = smoothstep(0.30, 0.69,
        fbm_dust(world_position * vec2(1.46, 1.08)
            + vec2(-elapsed * 0.12, elapsed * 0.06) + seed * 0.009));
    trailing_bank *= 1.0 - smoothstep(0.34, 1.13, abs(q.y + 0.18));
    float fog = max(low_bank * (0.55 + bank_noise * 0.45), trailing_bank * 0.48);

    float upper_falloff = 1.0 - smoothstep(-0.72, 0.53, q.y);
    float motes = falling_specks(p + warp * 0.10, 8.0, 0.53, 2.7)
        + falling_specks(p * vec2(1.07, 0.91) - warp * 0.08, 11.0, 0.31, 8.4) * 0.63;
    motes *= upper_falloff * (0.42 + fog * 0.58);

    vec2 floor_p = (dust_uv - vec2(0.5, 0.845)) * vec2(2.10, 6.35);
    float floor_haze = exp(-dot(floor_p * vec2(0.70, 1.24),
        floor_p * vec2(0.70, 1.24)) * 1.65);
    float moon_ripple = 1.0 - smoothstep(0.020, 0.072,
        abs(length(floor_p * vec2(0.91, 1.18))
            - mix(0.18, 0.83, contact)));
    moon_ripple *= floor_haze * (1.0 - smoothstep(0.34, 0.88, contact));

    float forward_density = fbm_dust((q + vec2(-0.07, -0.09)) * 2.1
        + world_flow - vec2(drift * 0.45, 0.0));
    float self_shadow = exp(-(fog * 1.41 + forward_density * low_bank * 0.56));
    float light = clamp(0.30 - q.x * 0.30 - q.y * 0.38, 0.0, 1.0);
    vec3 dusk = vec3(0.105, 0.055, 0.19);
    vec3 rose = mix(vec3(0.64, 0.20, 0.57), tint, 0.46);
    vec3 mauve = vec3(0.37, 0.20, 0.58);
    vec3 moon = vec3(0.84, 0.90, 1.08);
    vec3 color = mix(dusk, rose, bank_noise * 0.57 + fog * 0.22);
    color *= 0.42 + self_shadow * 0.43 + light * 0.38;
    color += mauve * fog * trailing_bank * 0.31;
    color += moon * motes * (0.58 + contact_flash * 0.34);
    color += moon * moon_ripple * (0.18 + contact_flash * 0.23);
    color += rose * floor_haze * 0.12;
    float alpha = fog * 0.54 + motes * 0.56 + floor_haze * 0.10
        + moon_ripple * 0.14;
    return vec4(color, min(alpha * contact_envelope(), 0.57));
}

vec4 sleep_mobile() {
    vec2 p = (dust_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent_axis = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent_axis);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float parcel = 1.0 - smoothstep(0.39, 0.88,
        length(vec2(along * 0.75, across * 1.24)));
    float trailing = smoothstep(-1.03, -0.19, along)
        * (1.0 - smoothstep(-0.12, 0.32, along))
        * (1.0 - smoothstep(0.12, 0.56, abs(across)));
    float caster_haze = 1.0 - smoothstep(0.43, 0.91,
        length(p * vec2(0.86, 1.13)));
    float barrier_smear = (1.0 - smoothstep(0.60, 0.97, abs(p.x)))
        * (1.0 - smoothstep(0.57, 1.02, abs(p.y)))
        * (0.68 + noise_dust(p * 4.2 + elapsed * 0.19) * 0.32);
    float silhouette = (parcel + trailing * 0.44) * projectile_mode
        + caster_haze * caster_mode + barrier_smear * barrier_mode;
    float cloud_noise = fbm_dust(p * 2.4 + world_position * 0.21
        + vec2(-elapsed * 0.13, elapsed * 0.07));
    float cloud = smoothstep(0.26, 0.72, cloud_noise + silhouette * 0.26)
        * silhouette;
    float motes = falling_specks(p, 7.2, 0.43, 4.3)
        + falling_specks(p * vec2(1.10, 0.92), 10.1, 0.28, 9.7) * 0.58;
    motes *= silhouette;
    float light = clamp(0.29 - p.x * 0.28 - p.y * 0.34, 0.0, 1.0)
        * exp(-cloud * 1.36);
    vec3 color = mix(vec3(0.105, 0.055, 0.19), mix(vec3(0.64, 0.20, 0.57), tint, 0.46),
        cloud_noise);
    color *= 0.40 + light * 0.69;
    color += vec3(0.84, 0.90, 1.08) * motes * 0.72;
    color += vec3(0.39, 0.21, 0.61) * trailing * projectile_mode * 0.22;
    float fade = smoothstep(0.0, 0.22, formation + travel) * (1.0 - dissipation);
    float alpha = cloud * 0.51 + motes * 0.56 + trailing * projectile_mode * 0.13;
    return vec4(color, alpha * fade);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? sleep_cell() : sleep_mobile();
    if (effect_mode < 0.5) {
        float contour = fbm_dust(world_position * 2.2
            + vec2(-elapsed * 0.11, elapsed * 0.07) + seed * 0.012);
        vec2 volume_p = (dust_uv - vec2(0.5, 0.69)) * vec2(2.12, 2.72);
        float volume_mask = 1.0 - smoothstep(0.48 + contour * 0.11, 1.02,
            length(volume_p * vec2(0.79, 1.47)));
        vec2 ground_p = (dust_uv - vec2(0.5, 0.845)) * vec2(2.12, 6.35);
        float ground_mask = 1.0 - smoothstep(0.60 + contour * 0.08, 1.04,
            length(ground_p));
        result.a *= max(volume_mask, ground_mask);
    }
    float edge_width = effect_mode < 0.5 ? 0.15 : 0.052;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), dust_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - dust_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
