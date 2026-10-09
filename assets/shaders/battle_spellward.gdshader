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
uniform vec3 tint : source_color = vec3(0.18, 0.58, 0.96);
varying vec2 ward_uv;
varying vec2 world_position;

void vertex() {
    ward_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_ward(vec2 p) {
    p = fract(p * vec2(173.61, 397.27));
    p += dot(p, p.yx + 43.13 + seed * 0.017);
    return fract(p.x * p.y);
}

float noise_ward(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_ward(i), hash_ward(i + vec2(1.0, 0.0)), f.x),
        mix(hash_ward(i + vec2(0.0, 1.0)), hash_ward(i + vec2(1.0)), f.x), f.y);
}

float fbm_ward(vec2 p) {
    float value = noise_ward(p) * 0.52;
    p = p * 2.07 + vec2(11.4, 4.8);
    value += noise_ward(p) * 0.30;
    p = p * 2.16 + vec2(2.9, 15.3);
    return value + noise_ward(p) * 0.18;
}

float ward_envelope() {
    float flash = contact_flash * 0.61;
    float lock = smoothstep(0.0, 0.18, contact)
        * (1.0 - smoothstep(0.52, 0.80, contact));
    float gleam = smoothstep(0.57, 0.74, contact)
        * (1.0 - smoothstep(0.89, 1.0, contact));
    return clamp(flash + lock + gleam * 0.35, 0.0, 1.0)
        * (1.0 - dissipation * 0.44);
}

float prism_spark(vec2 p, float scale, float salt, float rise) {
    vec2 grid_p = p * scale + vec2(salt, rise * 2.8);
    vec2 cell = floor(grid_p);
    vec2 local = fract(grid_p) - 0.5;
    float chosen = step(0.76, hash_ward(cell + salt));
    float diamond = 1.0 - smoothstep(0.055, 0.18,
        abs(local.x) + abs(local.y) * 1.28);
    float glint = 1.0 - smoothstep(0.016, 0.055,
        min(abs(local.x), abs(local.y)));
    return max(diamond, glint * 0.52) * chosen;
}

vec3 ward_palette(float band) {
    vec3 blue = mix(vec3(0.055, 0.34, 0.84), tint, 0.58);
    vec3 cyan = vec3(0.18, 0.84, 1.08);
    vec3 gold = vec3(1.22, 0.78, 0.20);
    return mix(mix(blue, cyan, smoothstep(0.05, 0.48, band)),
        gold, smoothstep(0.62, 0.96, band));
}

vec4 ward_cell() {
    vec2 p = (ward_uv - vec2(0.5, 0.69)) * vec2(2.15, 2.55);
    float grain_a = fbm_ward(world_position * vec2(1.21, 0.88)
        + vec2(elapsed * 0.13, seed * 0.012));
    float grain_b = fbm_ward(p.yx * 3.7 + vec2(-elapsed * 0.21, seed * 0.019));
    vec2 membrane_p = p * vec2(0.82, 1.05);
    float angle = atan(membrane_p.y, membrane_p.x);
    float distortion = (noise_ward(vec2(angle * 4.7, elapsed * 0.16 + seed)) - 0.5) * 0.10;
    float radius = length(membrane_p - vec2(0.0, 0.24));
    float membrane = 1.0 - smoothstep(0.038, 0.125,
        abs(radius - 0.70 - distortion));
    membrane *= 1.0 - smoothstep(0.43, 0.88, membrane_p.y);
    float pane = (1.0 - smoothstep(0.56, 0.88, radius - distortion))
        * (1.0 - smoothstep(0.34, 0.92, membrane_p.y));
    pane *= smoothstep(0.29, 0.70, grain_a) * 0.37;

    float seam_a = 1.0 - smoothstep(0.022, 0.078,
        abs(p.x * 0.71 + p.y * 0.48 + (grain_b - 0.5) * 0.12));
    float seam_b = 1.0 - smoothstep(0.020, 0.073,
        abs(p.x * 0.56 - p.y * 0.75 + (grain_a - 0.5) * 0.10));
    float seam_c = 1.0 - smoothstep(0.022, 0.080,
        abs(p.y + sin(p.x * 4.6 + seed) * 0.17));
    float seams = min(seam_a + seam_b + seam_c, 1.0) * pane;
    float prism_band = fract(grain_a * 0.43 + grain_b * 0.37 + p.y * 0.21);

    float sparks = prism_spark(p + vec2(0.0, contact * 0.21), 5.2, 2.7, elapsed * 0.18)
        + prism_spark(p * vec2(1.07, 0.91), 7.0, 8.4, elapsed * 0.24 + 0.31);
    sparks = min(sparks, 1.0) * (1.0 - smoothstep(0.54, 1.08, length(p)));
    sparks *= smoothstep(0.05, 0.30, contact + contact_flash * 0.12);

    vec2 floor_p = (ward_uv - vec2(0.5, 0.85)) * vec2(2.05, 6.18);
    float floor_refraction = exp(-dot(floor_p * vec2(0.71, 1.22),
        floor_p * vec2(0.71, 1.22)) * 1.62);
    float floor_facet = 1.0 - smoothstep(0.020, 0.074,
        abs(sin(floor_p.x * 8.3 + floor_p.y * 3.1 + grain_a * 4.2)));
    floor_facet *= floor_refraction * smoothstep(0.14, 0.72, length(floor_p));

    float light = clamp(0.56 - p.x * 0.31 - p.y * 0.22, 0.0, 1.0);
    vec3 navy = vec3(0.018, 0.09, 0.24);
    vec3 color = navy * pane * 0.48;
    color += ward_palette(prism_band) * pane * (0.42 + light * 0.46);
    color += ward_palette(fract(prism_band + 0.34)) * membrane * (0.55 + light * 0.42);
    color += vec3(1.18, 0.76, 0.18) * seams * (0.46 + contact_flash * 0.47);
    color += mix(vec3(0.22, 0.72, 1.08), vec3(1.28, 0.86, 0.27), grain_b)
        * sparks * 0.86;
    color += ward_palette(fract(prism_band + 0.18))
        * (floor_refraction * 0.12 + floor_facet * 0.34);
    float alpha = pane * 0.28 + membrane * 0.56 + seams * 0.31 + sparks * 0.51
        + floor_refraction * 0.11 + floor_facet * 0.25;
    return vec4(color, min(alpha * ward_envelope(), 0.61));
}

vec4 ward_mobile() {
    vec2 p = (ward_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float refracted_dart = (1.0 - smoothstep(0.10, 0.42,
        abs(across) + max(-along, 0.0) * 0.22))
        * (1.0 - smoothstep(0.50, 1.10, abs(along)));
    float caster_sparks = prism_spark(p + vec2(0.0, elapsed * 0.16), 5.8, 4.2,
        formation + elapsed * 0.08)
        * (1.0 - smoothstep(0.52, 1.04, length(p)));
    float warped_shell = 1.0 - smoothstep(0.035, 0.122,
        abs(length(p * vec2(0.78, 1.07)) - 0.68
            - (noise_ward(vec2(atan(p.y, p.x) * 4.4, elapsed * 0.18)) - 0.5) * 0.09));
    warped_shell *= 1.0 - smoothstep(0.54, 0.94, p.y);
    float silhouette = refracted_dart * projectile_mode + caster_sparks * caster_mode
        + warped_shell * barrier_mode;
    float facets = 1.0 - smoothstep(0.023, 0.083,
        min(abs(p.x * 0.72 + p.y * 0.49), abs(p.x * 0.55 - p.y * 0.76)));
    facets *= silhouette;
    float band = fract(noise_ward(p * 4.0) * 0.61 + p.y * 0.24);
    vec3 color = ward_palette(band) * (0.47 + silhouette * 0.42);
    color += vec3(1.20, 0.79, 0.19) * facets * (0.51 + contact_flash * 0.37);
    float alpha = (silhouette * 0.54 + facets * 0.35)
        * smoothstep(0.0, 0.22, formation + travel) * (1.0 - dissipation);
    return vec4(color, alpha);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? ward_cell() : ward_mobile();
    float edge_width = effect_mode < 0.5 ? 0.15 : 0.052;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), ward_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - ward_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
