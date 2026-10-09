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
uniform vec3 tint : source_color = vec3(0.30, 1.0, 0.70);
varying vec2 static_uv;
varying vec2 world_position;

void vertex() {
    static_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_static(vec2 p) {
    p = fract(p * vec2(181.19, 347.73));
    p += dot(p, p.yx + 39.31 + seed * 0.027);
    return fract(p.x * p.y);
}

float noise_static(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_static(i), hash_static(i + vec2(1.0, 0.0)), f.x),
        mix(hash_static(i + vec2(0.0, 1.0)), hash_static(i + vec2(1.0)), f.x), f.y);
}

float fbm_static(vec2 p) {
    float value = noise_static(p) * 0.51;
    p = p * 2.09 + vec2(5.7, 14.2);
    value += noise_static(p) * 0.31;
    p = p * 2.16 + vec2(17.4, 3.3);
    return value + noise_static(p) * 0.18;
}

float static_envelope() {
    float warning = (formation * 0.08 + travel * 0.05) * (1.0 - step(0.001, contact));
    float snap = smoothstep(0.0, 0.14, contact) * (1.0 - smoothstep(0.19, 0.42, contact));
    float crawl = smoothstep(0.16, 0.37, contact) * (1.0 - smoothstep(0.57, 0.81, contact));
    float fade = smoothstep(0.62, 0.80, contact) * (1.0 - smoothstep(0.91, 1.0, contact));
    return clamp(warning + snap + crawl * 0.73 + fade * 0.32, 0.0, 1.0)
        * (1.0 - dissipation * 0.35);
}

float wire(vec2 p, vec2 axis, float phase, float width) {
    vec2 tangent = vec2(-axis.y, axis.x);
    float along = dot(p, axis);
    float across = dot(p, tangent);
    float jitter = (noise_static(vec2(floor(along * 13.0), phase + floor(elapsed * 7.0))) - 0.5) * 0.17;
    float center = sin(along * 10.0 + phase + elapsed * 2.1) * 0.055 + jitter;
    return 1.0 - smoothstep(width, width * 4.6, abs(across - center));
}

vec4 static_cell() {
    vec2 p = (static_uv - vec2(0.5, 0.845)) * vec2(2.10, 5.75);
    vec2 world = world_position * 0.37;
    float broad = fbm_static(p * vec2(1.6, 2.0) + world + vec2(elapsed * 0.37, -elapsed * 0.19));
    float world_ion = fbm_static(world_position * vec2(1.23, 0.89)
        + vec2(elapsed * 0.37, -elapsed * 0.21) + seed * 0.012);
    float world_ion_fine = fbm_static(world_position * 2.8
        + vec2(-elapsed * 0.53, elapsed * 0.29) + 6.7);
    vec2 warp = vec2(fbm_static(p * 2.3 + vec2(3.2, elapsed * 0.42)),
        fbm_static(p.yx * 2.6 + vec2(8.8, -elapsed * 0.36))) - 0.5;
    vec2 q = p + warp * vec2(0.15, 0.07);
    float footprint = 1.0 - smoothstep(0.48 + broad * 0.18, 1.09,
        length(q * vec2(0.82, 1.13)));
    vec2 axis_a = normalize(vec2(1.0, 0.35));
    vec2 axis_b = normalize(vec2(-0.62, 1.0));
    float cyan_wire = wire(q, axis_a, 1.7, 0.014) * footprint;
    float yellow_wire = wire(q, axis_b, 5.3, 0.013) * footprint;
    float cross_node = cyan_wire * yellow_wire;
    float crawling = max(cyan_wire, yellow_wire);
    float grain = step(0.90, hash_static(floor((q + elapsed * 0.15) * 15.0)))
        * (1.0 - smoothstep(0.025, 0.10, length(fract((q + elapsed * 0.15) * 15.0) - 0.5)))
        * footprint;
    float low_haze = smoothstep(0.29, 0.69, broad + footprint * 0.23) * footprint;
    float ion_cloud = smoothstep(0.31, 0.68, world_ion * 0.62 + world_ion_fine * 0.38)
        * (1.0 - smoothstep(0.74, 1.31, abs(p.y)));
    float forward_haze = fbm_static((q + vec2(-0.10, -0.13)) * 1.9 + world);
    float self_shadow = exp(-(low_haze * 1.35 + forward_haze * footprint * 0.51));
    float directional_light = clamp(0.34 - q.x * 0.34 - q.y * 0.26, 0.0, 1.0);
    vec3 deep_teal = vec3(0.010, 0.075, 0.070);
    vec3 cyan = mix(vec3(0.045, 0.72, 0.85), tint * vec3(0.64, 0.82, 0.78), 0.41);
    vec3 yellow = vec3(1.12, 0.96, 0.22);
    vec3 white_node = vec3(1.28, 1.40, 0.82);
    vec3 color = mix(deep_teal, cyan * 0.37, broad) * low_haze
        * (0.38 + self_shadow * 0.43 + directional_light * 0.55);
    color += mix(cyan * 0.72, yellow * 0.54, world_ion_fine)
        * ion_cloud * (0.45 + directional_light * 0.32);
    color += cyan * cyan_wire * (0.56 + contact_flash * 0.33);
    color += yellow * yellow_wire * (0.54 + contact_flash * 0.37);
    color += white_node * cross_node * (0.72 + contact_flash * 0.88);
    color += mix(cyan, yellow, hash_static(floor(q * 12.0))) * grain * 0.78;
    color += cyan * footprint * contact_flash * 0.06;
    float alpha = low_haze * 0.36 + ion_cloud * 0.31 + crawling * 0.67
        + cross_node * 0.43 + grain * 0.47;
    return vec4(color, min(alpha * static_envelope(), 0.65));
}

vec4 static_mobile() {
    vec2 p = (static_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float projectile = 1.0 - smoothstep(0.35, 0.82, length(vec2(along * 0.69, across * 1.30)));
    float tail = smoothstep(-1.08, -0.20, along) * (1.0 - smoothstep(-0.16, 0.31, along))
        * (1.0 - smoothstep(0.08, 0.54, abs(across)));
    float caster = 1.0 - smoothstep(0.44, 0.91, length(p * vec2(0.86, 1.15)));
    float barrier = (1.0 - smoothstep(0.62, 0.97, abs(p.x)))
        * (1.0 - smoothstep(0.65, 1.03, abs(p.y)));
    float silhouette = (projectile + tail * 0.36) * projectile_mode
        + caster * caster_mode + barrier * barrier_mode;
    vec2 q = p + (vec2(fbm_static(p * 2.3), fbm_static(p.yx * 2.7)) - 0.5) * 0.12;
    float cyan_wire = wire(q, normalize(vec2(1.0, 0.32)), 2.3, 0.010) * silhouette;
    float yellow_wire = wire(q, normalize(vec2(-0.57, 1.0)), 6.4, 0.009) * silhouette;
    float haze_noise = fbm_static(p * 3.0 + vec2(elapsed * 0.39, -elapsed * 0.24));
    float haze = smoothstep(0.35, 0.73, haze_noise + silhouette * 0.22) * silhouette;
    float light = clamp(0.33 - p.x * 0.34 - p.y * 0.23, 0.0, 1.0) * exp(-haze * 1.37);
    vec3 color = mix(vec3(0.010, 0.073, 0.070), vec3(0.055, 0.55, 0.69), haze_noise)
        * haze * (0.40 + light * 0.74);
    color += mix(vec3(0.04, 0.78, 0.91), tint, 0.34) * cyan_wire * 0.69;
    color += vec3(1.14, 0.97, 0.23) * yellow_wire * 0.66;
    color += vec3(1.32, 1.42, 0.84) * cyan_wire * yellow_wire * (0.55 + contact_flash);
    float alpha = (haze * 0.24 + max(cyan_wire, yellow_wire) * 0.61
        + cyan_wire * yellow_wire * 0.34 + tail * projectile_mode * 0.12)
        * smoothstep(0.0, 0.21, formation + travel) * (1.0 - dissipation);
    return vec4(color, alpha);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? static_cell() : static_mobile();
    float edge_width = effect_mode < 0.5 ? 0.16 : 0.045;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), static_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - static_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
