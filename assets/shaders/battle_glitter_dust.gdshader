shader_type canvas_item;
render_mode unshaded;

// Seekable, shallow iridescent glitter dust.  World-space sampling lets neighbouring
// committed cells read as one bank while every carrier still clips locally.
uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float travel : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec2 map_origin = vec2(0.0);
uniform vec2 flow_bias = vec2(1.0, 0.0);
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(0.93, 0.71, 1.0);
varying vec2 dust_uv;
varying vec2 map_position;

void vertex() {
    dust_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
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
    vec3 drift = vec3(flow * vec2(-0.18, 0.09), elapsed * 0.075);
    float broad = noise3(p * 1.54 + drift + vec3(seed * 0.017));
    vec3 warped = p + (broad - 0.5) * vec3(0.37, 0.20, 0.28);
    float spread = mix(0.24, 1.0, smoothstep(0.0, 1.0, travel));
    float envelope = 1.0 - length(warped / vec3(1.58 * spread, 0.58, 0.90));
    float folds = turbulence(p * vec3(2.75, 3.45, 2.55) + drift
        + vec3(8.7, 13.2, 3.6));
    float hollow = exp(-dot(p.xy, p.xy) * 5.2) * inward * 0.34;
    float erosion = (1.0 - formation) * 0.18 + dissipation * 0.62;
    return clamp((envelope + (folds - 0.46) * 0.93 - hollow - 0.04 - erosion) * 3.1, 0.0, 1.0);
}

void fragment() {
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    vec2 world_flow = vec2(dot(map_position, direction), dot(map_position, tangent));
    world_flow.x -= elapsed * 0.16;
    world_flow.y += sin(world_flow.x * 0.55 + elapsed * 0.72) * 0.075;
    vec2 plane = (dust_uv - vec2(0.5, 0.59)) * vec2(3.34, 1.70);

    vec3 accumulated = vec3(0.0);
    float opacity = 0.0;
    float floor_glow = 1.0 - smoothstep(-0.55, 0.48, plane.y);
    vec3 light_dir = normalize(vec3(-0.42, -0.63, -0.66));
    for (int step_index = 0; step_index < 17; step_index++) {
        vec3 p = vec3(plane, -0.92 + float(step_index) * 0.112);
        float d = density_at(p, world_flow);
        if (d > 0.004 && opacity < 0.985) {
            float shadow = density_at(p + light_dir * 0.20, world_flow) * 1.42
                         + density_at(p + light_dir * 0.43, world_flow) * 0.82;
            float illumination = exp(-shadow);
            float floor_light = floor_glow;
            float dx = density_at(p + vec3(0.055, 0.0, 0.0), world_flow)
                - density_at(p - vec3(0.055, 0.0, 0.0), world_flow);
            float dy = density_at(p + vec3(0.0, 0.055, 0.0), world_flow)
                - density_at(p - vec3(0.0, 0.055, 0.0), world_flow);
            vec3 normal = normalize(vec3(-dx, -dy, 0.10));
            // Quantizing the light response gives each tiny density island a mineral facet.
            float facet = floor(clamp(dot(normal, -light_dir) * 0.5 + 0.5, 0.0, 1.0) * 5.0) / 4.0;
            float grain = hash3(floor((p + vec3(seed)) * vec3(15.0, 19.0, 13.0)));
            float sparkle = step(0.91, grain) * pow(facet, 3.0);
            vec3 purple_shadow = vec3(0.12, 0.025, 0.19);
            vec3 blue_green = vec3(0.06, 0.54, 0.55);
            vec3 mineral_gold = vec3(1.08, 0.55, 0.08);
            vec3 inner_glow = mix(blue_green, tint * vec3(0.92, 0.82, 1.05),
                clamp(illumination * 0.78 + floor_light * 0.18, 0.0, 1.0));
            vec3 body = mix(purple_shadow, inner_glow, 0.43 + illumination * 0.47);
            float rim = clamp((density_at(p - light_dir * 0.11, world_flow) - d) * 3.0, 0.0, 1.0);
            body += mix(blue_green, tint, 0.52) * rim * (0.44 + contact * 0.32);
            body += mix(mineral_gold, vec3(0.75, 1.08, 1.12), grain) * sparkle
                * (0.32 + contact * 0.58);
            body += tint * floor_light * (0.055 + contact * 0.035);
            float a = 1.0 - exp(-d * 0.117);
            accumulated += body * a * (1.0 - opacity);
            opacity += a * (1.0 - opacity);
        }
    }

    vec2 edge = smoothstep(vec2(0.0), vec2(0.115), dust_uv)
        * smoothstep(vec2(0.0), vec2(0.115), vec2(1.0) - dust_uv);
    float carrier_fade = edge.x * edge.y;
    float formed = smoothstep(0.0, 0.32, formation + travel);
    float fade = 1.0 - smoothstep(0.22, 1.0, dissipation);
    float readable = 0.58 + floor_glow * 0.13;
    COLOR = vec4(accumulated / max(opacity, 0.0001),
        opacity * carrier_fade * formed * fade * readable * COLOR.a);
}
