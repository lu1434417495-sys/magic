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
uniform vec3 tint : source_color = vec3(0.66, 0.28, 0.95);
varying vec2 mirage_uv;
varying vec2 world_position;

void vertex() {
    mirage_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_mirage(vec2 p) {
    p = fract(p * vec2(233.31, 117.17));
    p += dot(p, p.yx + 41.71 + seed * 0.021);
    return fract(p.x * p.y);
}

float noise_mirage(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_mirage(i), hash_mirage(i + vec2(1.0, 0.0)), f.x),
        mix(hash_mirage(i + vec2(0.0, 1.0)), hash_mirage(i + vec2(1.0)), f.x), f.y);
}

float fbm_mirage(vec2 p) {
    float value = noise_mirage(p) * 0.50;
    p = p * 2.03 + vec2(9.3, 2.7);
    value += noise_mirage(p) * 0.31;
    p = p * 2.19 + vec2(4.1, 15.8);
    return value + noise_mirage(p) * 0.19;
}

float field_envelope() {
    float whisper = (formation * 0.09 + travel * 0.05) * (1.0 - step(0.001, contact));
    float bloom = smoothstep(0.0, 0.18, contact) * (1.0 - smoothstep(0.22, 0.48, contact));
    float drift = smoothstep(0.16, 0.38, contact) * (1.0 - smoothstep(0.57, 0.82, contact));
    float memory = smoothstep(0.62, 0.78, contact) * (1.0 - smoothstep(0.90, 1.0, contact));
    return clamp(whisper + bloom + drift * 0.76 + memory * 0.34, 0.0, 1.0)
        * (1.0 - dissipation * 0.35);
}

vec3 spectral_palette(float band, float light) {
    vec3 violet = mix(vec3(0.19, 0.025, 0.36), tint * vec3(0.66, 0.56, 0.82), 0.46);
    vec3 gold = vec3(1.18, 0.66, 0.13);
    vec3 cyan = vec3(0.04, 0.78, 0.92);
    vec3 green = vec3(0.16, 0.93, 0.48);
    vec3 first = mix(violet, gold, smoothstep(0.05, 0.38, band));
    vec3 second = mix(cyan, green, smoothstep(0.58, 0.94, band));
    return mix(first, second, smoothstep(0.38, 0.69, band)) * (0.34 + light * 0.92);
}

vec4 mirage_cell() {
    vec2 p = (mirage_uv - vec2(0.5, 0.68)) * vec2(2.18, 2.52);
    vec2 world = world_position * 0.52;
    float stream = elapsed * 0.43;
    float warp_a = fbm_mirage(p * 1.52 + world + vec2(stream, -stream * 0.31));
    float warp_b = fbm_mirage(p.yx * 2.13 - world + vec2(7.4, stream * 0.72));
    float world_veil_noise = fbm_mirage(world_position * vec2(1.24, 0.91)
        + vec2(elapsed * 0.22, -elapsed * 0.14) + seed * 0.011);
    float world_ribbon = 1.0 - smoothstep(0.07, 0.24,
        abs(sin(world_position.x * 3.1 + world_position.y * 1.7
            + world_veil_noise * 3.6 + elapsed * 0.55)));
    vec2 q = p + vec2(warp_a - 0.5, warp_b - 0.5) * vec2(0.18, 0.10);
    float curtain_edge = 1.0 - smoothstep(0.62 + warp_b * 0.12, 1.02,
        abs(q.x) + max(-q.y, 0.0) * 0.14);
    curtain_edge *= 1.0 - smoothstep(0.74, 1.37, abs(q.y + 0.05));
    float veil = smoothstep(0.26, 0.69, warp_a * 0.57 + warp_b * 0.43) * curtain_edge;
    float continuous_veil = smoothstep(0.34, 0.68, world_veil_noise)
        * (0.58 + world_ribbon * 0.42)
        * (1.0 - smoothstep(0.72, 1.34, abs(q.y)));
    veil = max(veil, continuous_veil * 0.58);
    float refraction = 1.0 - smoothstep(0.025, 0.10,
        abs(sin(q.x * 11.0 + q.y * 4.2 + warp_a * 4.0 + stream * 2.0)));
    refraction *= veil;
    float ghost_a = 1.0 - smoothstep(0.07, 0.19,
        abs(length((q - vec2(-0.27, 0.04)) * vec2(1.0, 1.7)) - 0.34));
    float ghost_b = 1.0 - smoothstep(0.06, 0.17,
        abs(length((q - vec2(0.32, -0.10)) * vec2(1.0, 1.55)) - 0.29));
    float ghost_erosion = smoothstep(0.35, 0.67,
        fbm_mirage(world_position * 2.3 + q * 1.2 - elapsed * 0.21));
    float afterimages = (ghost_a + ghost_b * 0.78) * curtain_edge
        * (0.32 + warp_b * 0.52) * ghost_erosion;
    vec2 floor_p = (mirage_uv - vec2(0.5, 0.845)) * vec2(2.1, 6.2);
    float floor_haze = exp(-dot(floor_p * vec2(0.73, 1.18), floor_p * vec2(0.73, 1.18)) * 1.55);
    float floor_threads = 1.0 - smoothstep(0.022, 0.080,
        abs(sin(atan(floor_p.y, floor_p.x) * 7.0 + length(floor_p) * 11.0 - elapsed * 1.2)));
    floor_threads *= floor_haze * smoothstep(0.18, 0.72, length(floor_p));
    float depth_shadow = exp(-(veil + afterimages * 0.42) * 1.38);
    float directed_light = clamp(0.32 - q.x * 0.28 - q.y * 0.18, 0.0, 1.0);
    float prism_band = fract(warp_a * 0.48 + warp_b * 0.31 + q.y * 0.21 + elapsed * 0.035);
    vec3 color = spectral_palette(prism_band, depth_shadow * 0.61 + directed_light * 0.64);
    color += spectral_palette(fract(prism_band + 0.31), 1.0) * refraction * 0.77;
    color += vec3(0.48, 0.075, 0.82) * veil * (0.48 + directed_light * 0.25);
    color += vec3(0.10, 0.82, 0.91) * refraction * 0.36;
    color += vec3(1.18, 0.62, 0.14) * afterimages * 0.68;
    color += mix(vec3(0.58, 0.17, 0.86), vec3(1.20, 0.67, 0.16), warp_b)
        * floor_threads * (0.30 + contact * 0.48 + contact_flash * 0.64);
    color += vec3(0.08, 0.52, 0.58) * floor_haze * 0.14;
    float alpha = veil * 0.51 + refraction * 0.43 + afterimages * 0.31
        + floor_haze * 0.15 + floor_threads * 0.29;
    return vec4(color, min(alpha * field_envelope(), 0.65));
}

vec4 mirage_mobile() {
    vec2 p = (mirage_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float warp_a = fbm_mirage(p * 2.6 + vec2(elapsed * 0.47, -elapsed * 0.33));
    float warp_b = fbm_mirage(p.yx * 4.2 + vec2(-elapsed * 0.58, elapsed * 0.26));
    float dart = (1.0 - smoothstep(0.16, 0.67, abs(across) + max(-along, 0.0) * 0.19))
        * (1.0 - smoothstep(0.48, 1.08, abs(along)));
    float caster_fan = (1.0 - smoothstep(0.17, 0.73,
        abs(p.x) - max(-p.y, 0.0) * 0.25 + warp_a * 0.11))
        * (1.0 - smoothstep(0.70, 1.05, abs(p.y)));
    float barrier_sheet = (1.0 - smoothstep(0.70, 0.98, abs(p.x)))
        * (1.0 - smoothstep(0.62, 1.02, abs(p.y + sin(p.x * 6.0 + elapsed) * 0.09)));
    float silhouette = dart * projectile_mode + caster_fan * caster_mode + barrier_sheet * barrier_mode;
    float layered = smoothstep(0.24, 0.70, warp_a + silhouette * 0.25) * silhouette;
    float silk = 1.0 - smoothstep(0.018, 0.078,
        abs(sin(across * 12.0 + along * 4.0 + warp_b * 5.0 + elapsed * 1.6)));
    silk *= layered;
    float ghost = 1.0 - smoothstep(0.055, 0.16,
        abs(length((p + vec2(0.13, -0.06)) * vec2(0.84, 1.18)) - 0.48));
    ghost *= silhouette;
    float shade = exp(-layered * 1.46);
    float light = clamp(0.40 - p.x * 0.28 - p.y * 0.16, 0.0, 1.0) * shade;
    float band = fract(warp_a * 0.53 + warp_b * 0.28 + p.y * 0.19 + elapsed * 0.04);
    vec3 color = spectral_palette(band, light + 0.19);
    color += spectral_palette(fract(band + 0.37), 1.0) * silk * 0.80;
    color += vec3(0.12, 0.87, 0.69) * ghost * 0.31;
    color += vec3(1.20, 0.63, 0.16) * contact_flash * layered * 0.34;
    float alpha = (layered * 0.50 + silk * 0.38 + ghost * 0.22)
        * smoothstep(0.0, 0.24, formation + travel) * (1.0 - dissipation);
    return vec4(color, alpha);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? mirage_cell() : mirage_mobile();
    if (effect_mode < 0.5) {
        // Erode the complete density layer too; world-space cloud additions
        // must not expose the rectangular drawing carrier.
        float contour_a = fbm_mirage(world_position * 2.1 + vec2(elapsed * 0.17, -elapsed * 0.23));
        float contour_b = fbm_mirage(world_position * 2.7 + vec2(6.8, 2.3) - elapsed * 0.13);
        vec2 volume_p = (mirage_uv - vec2(0.5, 0.59)) * vec2(2.18, 2.10);
        volume_p += (vec2(contour_a, contour_b) - vec2(0.5)) * 0.25;
        float volume_mask = 1.0 - smoothstep(0.52 + contour_b * 0.14, 1.00, length(volume_p));
        vec2 ground_p = (mirage_uv - vec2(0.5, 0.845)) * vec2(2.16, 6.20);
        float ground_mask = 1.0 - smoothstep(0.61 + contour_a * 0.10, 1.02, length(ground_p));
        result.a *= max(volume_mask, ground_mask);
    }
    float edge_width = effect_mode < 0.5 ? 0.16 : 0.055;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), mirage_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - mirage_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
