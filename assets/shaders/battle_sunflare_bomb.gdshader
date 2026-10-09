shader_type canvas_item;
render_mode unshaded;

// Seekable fire volume with deterministic self-shadowing. Neighbouring cells
// share world-space flow while each carrier clips to the committed footprint.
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
uniform vec3 tint : source_color = vec3(1.0, 0.45, 0.07);
varying vec2 flame_uv;
varying vec2 map_position;

void vertex() {
    flame_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    map_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}
float hash3(vec3 p) {
    p = fract(p * 0.1031);
    p += dot(p, p.yzx + 33.33 + seed * 0.013);
    return fract((p.x + p.y) * p.z);
}
float noise3(vec3 p) {
    vec3 i = floor(p);
    vec3 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mix(hash3(i), hash3(i + vec3(1,0,0)), f.x),
                   mix(hash3(i + vec3(0,1,0)), hash3(i + vec3(1,1,0)), f.x), f.y),
               mix(mix(hash3(i + vec3(0,0,1)), hash3(i + vec3(1,0,1)), f.x),
                   mix(hash3(i + vec3(0,1,1)), hash3(i + vec3(1,1,1)), f.x), f.y), f.z);
}

float turbulence(vec3 p) {
    float n = noise3(p) * 0.52;
    p = p * 2.03 + vec3(11.7, 4.2, 8.6);
    n += noise3(p) * 0.29;
    p = p * 2.11 + vec3(3.4, 16.8, 6.1);
    return n + noise3(p) * 0.19;
}

float density_at(vec3 p, vec2 flow) {
    float inward = 1.0 - smoothstep(0.08, 0.72, travel);
    float outward = smoothstep(0.45, 1.0, contact) * 0.23;
    p.xy *= mix(1.22, 0.88, travel);
    p.xy *= 1.0 - outward;
    vec3 drift = vec3(flow.x * -0.12, elapsed * 0.36 + flow.y * 0.08, elapsed * 0.11);
    float broad = noise3(p * 1.47 + drift + vec3(seed * 0.017));
    vec3 warped = p + (broad - 0.5) * vec3(0.42, 0.30, 0.31);
    float spread = mix(0.24, 1.0, smoothstep(0.0, 1.0, travel));
    float base = smoothstep(-0.46, 0.44, warped.y);
    float column = mix(0.56, 1.0, base);
    float envelope = 1.0 - length(warped / vec3(1.42 * spread * column, 0.92, 0.88));
    float tongues = sin(warped.x * 5.7 + warped.y * 4.2 - elapsed * 5.0) * 0.08;
    float folds = turbulence(p * vec3(2.75, 3.80, 2.55) + drift
        + vec3(8.7, 13.2, 3.6));
    float hollow = exp(-dot(p.xy, p.xy) * 5.2) * inward * 0.34;
    float erosion = (1.0 - formation) * 0.18 + dissipation * 0.62;
    return clamp((envelope + tongues + (folds - 0.46) * 1.04 - hollow
        - 0.03 - erosion) * 3.15, 0.0, 1.0);
}

void fragment() {
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    vec2 world_flow = vec2(dot(map_position, direction), dot(map_position, tangent));
    world_flow.x -= elapsed * 0.11;
    world_flow.y += sin(world_flow.x * 0.72 + elapsed * 1.3) * 0.10;
    vec2 plane = (flame_uv - vec2(0.5, 0.61)) * vec2(3.18, 2.34);

    vec3 accumulated = vec3(0.0);
    float opacity = 0.0;
    float base_heat = smoothstep(-0.72, 0.58, plane.y);
    vec3 light_dir = normalize(vec3(-0.42, -0.63, -0.66));
    for (int step = 0; step < 17; step++) {
        vec3 p = vec3(plane, -0.92 + float(step) * 0.112);
        float d = density_at(p, world_flow);
        if (d > 0.004 && opacity < 0.985) {
            float shadow = density_at(p + light_dir * 0.20, world_flow) * 0.92
                         + density_at(p + light_dir * 0.43, world_flow) * 0.46;
            float illumination = exp(-shadow);
            float floor_light = base_heat;
            vec3 smoke_shadow = vec3(0.075, 0.018, 0.012);
            vec3 red_ash = vec3(0.34, 0.035, 0.018);
            vec3 inner_glow = mix(red_ash, tint * vec3(1.18, 1.07, 0.72),
                clamp(illumination * 0.78 + floor_light * 0.18, 0.0, 1.0));
            vec3 body = mix(smoke_shadow, inner_glow, 0.38 + illumination * 0.62);
            float rim = clamp((density_at(p - light_dir * 0.11, world_flow) - d) * 3.0, 0.0, 1.0);
            body += mix(vec3(0.92, 0.12, 0.015), tint, 0.57) * rim * (0.48 + contact * 0.36);
            body += vec3(1.0, 0.61, 0.13) * floor_light * (0.075 + contact * 0.055);
            float thermal = smoothstep(0.23, 0.80, d) * floor_light;
            vec3 thermal_color = mix(vec3(1.0, 0.28, 0.025),
                vec3(1.0, 0.91, 0.60), smoothstep(0.26, 0.92, thermal));
            body += thermal_color * thermal * (0.34 + floor_light * 0.28);
            float flash_shape = smoothstep(0.28, 0.86,
                noise3(p * vec3(3.2, 5.8, 3.0) + vec3(seed * .031, elapsed * -2.8, 7.1)));
            body += vec3(1.16, 1.08, .84) * contact_flash
                * floor_light * (0.34 + flash_shape * 0.92);
            float a = 1.0 - exp(-d * 0.117);
            accumulated += body * a * (1.0 - opacity);
            opacity += a * (1.0 - opacity);
        }
    }

    vec2 edge = smoothstep(vec2(0.0), vec2(0.115), flame_uv)
        * smoothstep(vec2(0.0), vec2(0.115), vec2(1.0) - flame_uv);
    float carrier_fade = edge.x * edge.y;
    float formed = smoothstep(0.0, 0.32, formation + travel);
    float fade = 1.0 - smoothstep(0.22, 1.0, dissipation);
    float readable = 0.70 + base_heat * 0.22 + contact_flash * 0.10;
    COLOR = vec4(accumulated / max(opacity, 0.0001),
        opacity * carrier_fade * formed * fade * readable * COLOR.a);
}
