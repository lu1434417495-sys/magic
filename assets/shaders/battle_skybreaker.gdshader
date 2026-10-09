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
uniform vec3 tint : source_color = vec3(0.20, 0.30, 1.0);
varying vec2 sky_uv;
varying vec2 world_position;

void vertex() {
    sky_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_sky(vec2 p) {
    p = fract(p * vec2(137.13, 417.71));
    p += dot(p, p.yx + 33.37 + seed * 0.023);
    return fract(p.x * p.y);
}

float noise_sky(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_sky(i), hash_sky(i + vec2(1.0, 0.0)), f.x),
        mix(hash_sky(i + vec2(0.0, 1.0)), hash_sky(i + vec2(1.0)), f.x), f.y);
}

float fbm_sky(vec2 p) {
    float value = noise_sky(p) * 0.53;
    p = p * 2.08 + vec2(8.7, 2.9);
    value += noise_sky(p) * 0.30;
    p = p * 2.14 + vec2(3.4, 15.1);
    return value + noise_sky(p) * 0.17;
}

float sky_envelope() {
    float warning = (formation * 0.07 + travel * 0.04) * (1.0 - step(0.001, contact));
    float strike = smoothstep(0.0, 0.11, contact) * (1.0 - smoothstep(0.16, 0.34, contact));
    float branch = smoothstep(0.12, 0.29, contact) * (1.0 - smoothstep(0.48, 0.72, contact));
    float afterglow = smoothstep(0.53, 0.72, contact) * (1.0 - smoothstep(0.88, 1.0, contact));
    return clamp(warning + strike + branch * 0.72 + afterglow * 0.31, 0.0, 1.0)
        * (1.0 - dissipation);
}

float lightning_line(vec2 p, float salt, float width) {
    float step_y = floor((p.y + 1.2) * 18.0);
    float bend_a = noise_sky(vec2(step_y * 0.23 + salt, seed * 0.07)) - 0.5;
    float bend_b = noise_sky(vec2(step_y * 0.51 + salt * 1.9, 7.3)) - 0.5;
    float center = bend_a * 0.24 + bend_b * 0.11 + sin(p.y * 11.0 + salt) * 0.025;
    float segment = 1.0 - smoothstep(width, width * 4.6, abs(p.x - center));
    return segment * (1.0 - smoothstep(0.94, 1.16, abs(p.y)));
}

float forked_lightning(vec2 p) {
    float trunk = lightning_line(p, 1.7, 0.012);
    vec2 branch_a = vec2(p.x - 0.20 - max(-p.y, 0.0) * 0.22, p.y + 0.04);
    vec2 branch_b = vec2(p.x + 0.24 + max(p.y, 0.0) * 0.18, p.y - 0.13);
    float fork_a = lightning_line(branch_a * vec2(1.30, 1.0), 5.2, 0.010)
        * (1.0 - smoothstep(-0.52, 0.10, p.y));
    float fork_b = lightning_line(branch_b * vec2(1.24, 1.0), 9.1, 0.009)
        * smoothstep(-0.12, 0.58, p.y);
    return clamp(trunk + fork_a * 0.78 + fork_b * 0.68, 0.0, 1.0);
}

vec4 skybreaker_cell() {
    vec2 p = (sky_uv - vec2(0.5, 0.52)) * vec2(2.25, 1.45);
    float broad = fbm_sky(p * vec2(1.7, 2.2) + world_position * 0.31
        + vec2(-elapsed * 0.18, elapsed * 0.09));
    vec2 warp = vec2(fbm_sky(p * 2.6 + vec2(3.4, elapsed * 0.21)),
        fbm_sky(p.yx * 2.4 + vec2(9.1, -elapsed * 0.16))) - 0.5;
    vec2 q = p + warp * vec2(0.12, 0.06);
    float upper_bank = (1.0 - smoothstep(0.38 + broad * 0.17, 1.05,
        abs(q.x) + max(q.y + 0.50, 0.0) * 0.25))
        * (1.0 - smoothstep(-0.18, 0.42, q.y));
    float lower_vapor = (1.0 - smoothstep(0.30 + broad * 0.12, 0.82,
        abs(q.x) + abs(q.y - 0.63) * 0.23))
        * smoothstep(0.19, 0.82, q.y);
    float cloud = smoothstep(0.31, 0.72, broad + (upper_bank + lower_vapor) * 0.22)
        * clamp(upper_bank + lower_vapor * 0.36, 0.0, 1.0);
    float bolt = forked_lightning(q * vec2(1.0, 0.91));
    float halo = forked_lightning(q * vec2(0.98, 0.91))
        * (1.0 - smoothstep(0.018, 0.12, abs(q.x)));
    vec2 floor_p = (sky_uv - vec2(0.5, 0.845)) * vec2(2.0, 6.1);
    float floor_light = exp(-dot(floor_p * vec2(0.68, 1.26), floor_p * vec2(0.68, 1.26)) * 1.78);
    float ground_forks = 1.0 - smoothstep(0.020, 0.075,
        abs(sin(atan(floor_p.y, floor_p.x) * 6.0 + seed) * length(floor_p)));
    ground_forks *= floor_light * smoothstep(0.17, 0.76, length(floor_p));
    float self_shadow = exp(-(cloud * 1.46
        + fbm_sky((q + vec2(-0.10, -0.12)) * 1.8) * upper_bank * 0.66));
    float directional_light = clamp(0.30 - q.x * 0.30 - q.y * 0.20, 0.0, 1.0);
    vec3 storm_blue = vec3(0.025, 0.055, 0.20);
    vec3 charged_violet = mix(vec3(0.20, 0.08, 0.62), tint * vec3(0.62, 0.70, 0.96), 0.43);
    vec3 electric_blue = vec3(0.20, 0.68, 1.34);
    vec3 white_core = vec3(1.35, 1.52, 1.62);
    vec3 color = mix(storm_blue, charged_violet, broad * 0.68)
        * cloud * (0.40 + self_shadow * 0.42 + directional_light * 0.55);
    color += electric_blue * halo * (0.63 + contact_flash * 0.48);
    color += white_core * bolt * (0.94 + contact_flash * 0.86);
    color += electric_blue * (floor_light * 0.15 + ground_forks * (0.37 + contact_flash * 0.58));
    float alpha = cloud * 0.39 + halo * 0.42 + bolt * 0.91 + floor_light * 0.08 + ground_forks * 0.27;
    return vec4(color, alpha * sky_envelope());
}

vec4 skybreaker_mobile() {
    vec2 p = (sky_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    vec2 oriented = vec2(dot(p, tangent), dot(p, direction));
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float dart = (1.0 - smoothstep(0.11, 0.42, abs(oriented.x)))
        * (1.0 - smoothstep(0.58, 1.06, abs(oriented.y)));
    float caster_column = (1.0 - smoothstep(0.25, 0.74, abs(p.x)))
        * (1.0 - smoothstep(0.69, 1.03, abs(p.y)));
    float barrier_sheet = (1.0 - smoothstep(0.61, 0.97, abs(p.x)))
        * (1.0 - smoothstep(0.67, 1.03, abs(p.y)));
    float silhouette = dart * projectile_mode + caster_column * caster_mode + barrier_sheet * barrier_mode;
    vec2 bolt_p = projectile_mode > 0.5 ? oriented : p;
    float bolt = forked_lightning(bolt_p) * silhouette;
    float cloud_noise = fbm_sky(p * 3.0 + vec2(-elapsed * 0.26, elapsed * 0.14));
    float cloud = smoothstep(0.34, 0.73, cloud_noise + silhouette * 0.23) * silhouette;
    float self_shadow = exp(-cloud * 1.49);
    float light = clamp(0.31 - p.x * 0.32 - p.y * 0.23, 0.0, 1.0);
    vec3 color = mix(vec3(0.024, 0.052, 0.19), vec3(0.20, 0.09, 0.62), cloud_noise)
        * cloud * (0.39 + self_shadow * 0.38 + light * 0.57);
    color += vec3(0.20, 0.69, 1.35) * bolt * 0.58;
    color += vec3(1.35, 1.52, 1.62) * bolt * (0.67 + contact_flash * 0.81);
    float alpha = (cloud * 0.43 + bolt * 0.92)
        * smoothstep(0.0, 0.20, formation + travel) * (1.0 - dissipation);
    return vec4(color, alpha);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? skybreaker_cell() : skybreaker_mobile();
    vec2 edge = smoothstep(vec2(0.0), vec2(0.045), sky_uv)
        * smoothstep(vec2(0.0), vec2(0.045), vec2(1.0) - sky_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
