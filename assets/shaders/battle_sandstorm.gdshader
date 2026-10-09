shader_type canvas_item;
render_mode unshaded;

// World-space erosion keeps neighbouring cell curtains visually continuous
// while the camera pans or zooms.
// The player owns time/fade; this material never outlives the action.
uniform float elapsed = 0.0;
uniform vec2 wind_dir = vec2(1.0, 0.0);
uniform float gust : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float tile_scale = 96.0;
uniform vec2 map_origin = vec2(0.0);
uniform vec4 carrier_rect = vec4(-69.12, -38.4, 138.24, 46.08);
uniform vec3 tint = vec3(0.88, 0.74, 0.50);
varying vec2 map_position;
varying vec2 carrier_uv;

void vertex() {
    carrier_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    map_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash3(vec3 p) {
    p = fract(p * 0.1031);
    p += dot(p, p.yzx + 33.33);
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
    float n = noise3(p) * 0.55;
    p = p * 2.03 + vec3(11.7, 5.2, 8.9);
    n += noise3(p) * 0.29;
    p = p * 2.07 + vec3(3.1, 17.4, 6.6);
    return n + noise3(p) * 0.16;
}

float volume_density(vec3 p, vec2 flow) {
    vec3 travel = vec3(flow * vec2(0.72, 0.92), elapsed * 0.10);
    float broad = noise3(p * 1.63 + travel);
    vec3 warped = p + (broad - 0.5) * vec3(0.30, 0.24, 0.22);
    float envelope = 1.0 - length(warped / vec3(1.54, 0.64, 0.85));
    float folds = turbulence(p * vec3(2.8, 3.4, 2.7) + travel
        + vec3(19.2, 7.4, 3.8));
    float erosion = dissipation * 0.46;
    return clamp((envelope + (folds - 0.47) * 0.94 - 0.035 - erosion) * 3.4, 0.0, 1.0);
}

void fragment() {
    float carrier_alpha = COLOR.a;
    vec2 direction = length(wind_dir) > 0.001 ? normalize(wind_dir) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    vec2 edge = smoothstep(vec2(0.0), vec2(0.105), carrier_uv)
        * smoothstep(vec2(0.0), vec2(0.105), vec2(1.0) - carrier_uv);
    float boundary = edge.x * edge.y;
    vec2 plane = (carrier_uv - vec2(0.5, 0.58)) * vec2(3.30, 1.78);

    vec2 wind_space = vec2(dot(map_position, direction), dot(map_position, tangent));
    wind_space.x -= elapsed * mix(1.45, 2.75, gust);
    wind_space.y += sin(elapsed * 0.74 + wind_space.x * 0.36) * 0.08;

    vec3 accumulated = vec3(0.0);
    float opacity = 0.0;
    vec3 light_dir = normalize(vec3(-0.46, -0.58, -0.67));
    for (int step = 0; step < 14; step++) {
        float depth = -0.93 + float(step) * (1.86 / 13.0);
        vec3 p = vec3(plane, depth);
        float density = volume_density(p, wind_space);
        if (density > 0.002 && opacity < 0.985) {
            float shadow = volume_density(p + light_dir * 0.22, wind_space) * 1.45
                         + volume_density(p + light_dir * 0.46, wind_space) * 0.85;
            float illumination = exp(-shadow);
            float upper_scatter = 1.0 - smoothstep(0.08, 0.92, carrier_uv.y);
            vec3 dark_core = vec3(0.25, 0.18, 0.105);
            vec3 warm_body = mix(vec3(0.63, 0.46, 0.27), tint, 0.15);
            vec3 warm_edge = mix(vec3(0.97, 0.78, 0.51), tint, 0.20);
            vec3 lit_body = mix(warm_body, warm_edge, upper_scatter * 0.78);
            vec3 body = mix(dark_core, lit_body,
                clamp(illumination * 0.81 + upper_scatter * 0.22, 0.0, 1.0));
            float rim = clamp((volume_density(p - light_dir * 0.10, wind_space)
                - density) * 2.8, 0.0, 1.0);
            body += vec3(0.38, 0.27, 0.13) * rim;
            float sample_alpha = 1.0 - exp(-density * 0.125);
            accumulated += body * sample_alpha * (1.0 - opacity);
            opacity += sample_alpha * (1.0 - opacity);
        }
    }
    float fine = noise3(vec3(wind_space * vec2(4.2, 6.3), elapsed * 1.7));
    float glint = smoothstep(0.91, 0.985, fine) * boundary;
    vec3 color = accumulated / max(opacity, 0.0001);
    color += vec3(0.18, 0.125, 0.058) * glint;
    COLOR = vec4(color, opacity * boundary * carrier_alpha * 0.76 * (1.0 - dissipation));
}
