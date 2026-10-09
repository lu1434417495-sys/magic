shader_type canvas_item;
render_mode unshaded;

// Seekable low whiteout. Adjacent allowed-cell carriers share world-space
// sampling, while each carrier remains locally clipped and depth-sorted.
uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float travel : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform bool impact_applied = false;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec2 map_origin = vec2(0.0);
uniform vec2 wind_direction = vec2(1.0, 0.0);
uniform vec2 sweep_origin = vec2(0.0);
uniform float sweep_min = -3.0;
uniform float sweep_max = 3.0;
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(0.92, 0.98, 1.0);
varying vec2 snow_uv;
varying vec2 map_position;

void vertex() {
    snow_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    map_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash3(vec3 p) {
    p = fract(p * 0.1031);
    p += dot(p, p.yzx + 33.33 + seed * 0.019);
    return fract((p.x + p.y) * p.z);
}

float noise3(vec3 p) {
    vec3 i = floor(p);
    vec3 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mix(hash3(i), hash3(i + vec3(1.0, 0.0, 0.0)), f.x),
                   mix(hash3(i + vec3(0.0, 1.0, 0.0)), hash3(i + vec3(1.0, 1.0, 0.0)), f.x), f.y),
               mix(mix(hash3(i + vec3(0.0, 0.0, 1.0)), hash3(i + vec3(1.0, 0.0, 1.0)), f.x),
                   mix(hash3(i + vec3(0.0, 1.0, 1.0)), hash3(i + vec3(1.0)), f.x), f.y), f.z);
}

float turbulence(vec3 p) {
    float n = noise3(p) * 0.51;
    p = p * 2.03 + vec3(13.7, 4.8, 8.2);
    n += noise3(p) * 0.30;
    p = p * 2.11 + vec3(3.1, 17.2, 5.9);
    return n + noise3(p) * 0.19;
}

float storm_density(vec3 p, vec2 flow) {
    float gust = noise3(vec3(flow * vec2(0.52, 1.15), elapsed * 0.18 + seed * 0.013));
    p.x += (gust - 0.5) * 0.34;
    p.y += sin(flow.x * 1.35 + elapsed * 1.8 + p.z * 2.2) * 0.08;
    // Height is local for terrain depth; the mass and wavefront are shared
    // across the entire field rather than restarted as a sphere per cell.
    float envelope = 1.0 - abs(p.y / 0.82) - abs(p.z) * 0.24;
    float billows = turbulence(p * vec3(2.5, 3.4, 2.6)
        + vec3(flow * vec2(-0.24, 0.11), elapsed * 0.12));
    float wind_sheets = noise3(vec3(flow.x * 3.2 - elapsed * 1.7,
        flow.y * 6.8 + p.z * 1.6, p.z * 2.4));
    float erosion = (1.0 - formation) * 0.20 + dissipation * 0.68;
    return clamp((envelope + (billows - 0.47) * 0.82
        + (wind_sheets - 0.54) * 0.31 - 0.05 - erosion) * 3.15, 0.0, 1.0);
}

float flake_layer(vec2 flow, float depth) {
    vec2 drift = vec2(flow.x * 3.7 - elapsed * (4.6 + depth * 1.4),
        flow.y * 9.5 + elapsed * 0.52);
    vec2 cell = floor(drift);
    vec2 local = fract(drift) - vec2(0.5);
    float random = hash3(vec3(cell, floor(depth * 13.0) + seed));
    local.x += local.y * (0.62 + random * 0.38);
    float streak = exp(-abs(local.y) * 18.0)
        * exp(-abs(local.x) * (7.0 + random * 7.0));
    return streak * step(0.70, random);
}

void fragment() {
    vec2 direction = length(wind_direction) > 0.001
        ? normalize(wind_direction) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    vec2 relative_position = map_position - sweep_origin;
    vec2 fixed_flow = vec2(dot(relative_position, direction), dot(relative_position, tangent));
    vec2 world_flow = fixed_flow;
    world_flow.x -= elapsed * 0.35;
    world_flow.y += sin(world_flow.x * 0.85 + elapsed * 1.2) * 0.09;
    vec2 plane = vec2(world_flow.x * 0.30, (snow_uv.y - 0.60) * 1.45);
    float front = mix(sweep_min - 1.20, sweep_max + 0.55, travel)
        + (impact_applied ? dissipation * 3.0 : 0.0);
    float behind_front = front - fixed_flow.x;
    float sheet = exp(-pow(behind_front / 1.05, 2.0));
    float wake = smoothstep(0.0, 0.60, behind_front) * exp(-max(behind_front, 0.0) * 0.56) * 0.24;
    float contact_light = impact_applied ? exp(-contact * 16.0) * 0.13 : 0.0;

    vec3 accumulated = vec3(0.0);
    float opacity = 0.0;
    float ground_light = 1.0 - smoothstep(-0.60, 0.45, plane.y);
    vec3 light_dir = normalize(vec3(-0.48, -0.64, -0.60));

    for (int step_index = 0; step_index < 17; step_index++) {
        float depth = -0.94 + float(step_index) * 0.115;
        vec3 p = vec3(plane, depth);
        float density = storm_density(p, world_flow);
        if (density > 0.004 && opacity < 0.985) {
            float shadow = storm_density(p + light_dir * 0.20, world_flow) * 1.43
                         + storm_density(p + light_dir * 0.43, world_flow) * 0.81;
            float illumination = exp(-shadow);
            vec3 indigo_shadow = vec3(0.075, 0.105, 0.245);
            vec3 cyan_fold = vec3(0.18, 0.58, 0.73);
            vec3 silver_light = mix(tint, vec3(1.02, 1.04, 1.08), 0.64);
            float lit = clamp(illumination * 0.78 + ground_light * 0.17, 0.0, 1.0);
            vec3 body = mix(indigo_shadow, mix(cyan_fold, silver_light, lit), 0.38 + lit * 0.52);
            float rim = clamp((storm_density(p - light_dir * 0.10, world_flow) - density)
                * 3.1, 0.0, 1.0);
            body += vec3(0.30, 0.76, 1.02) * rim * (0.34 + contact_light);
            body += vec3(0.17, 0.55, 0.82) * ground_light * (0.045 + contact * 0.025);
            float flake = flake_layer(world_flow + vec2(depth * 0.23), depth);
            body += vec3(0.72, 0.94, 1.12) * flake * 0.48;
            float a = 1.0 - exp(-density * 0.105);
            a += flake * 0.018;
            accumulated += body * a * (1.0 - opacity);
            opacity += a * (1.0 - opacity);
        }
    }

    vec2 edge = smoothstep(vec2(0.0), vec2(0.06), snow_uv)
        * smoothstep(vec2(0.0), vec2(0.06), vec2(1.0) - snow_uv);
    float carrier_fade = edge.x * edge.y;
    float formed = smoothstep(0.0, 0.34, formation + travel);
    float fade = 1.0 - smoothstep(0.18, 1.0, dissipation);
    float readable = 0.40 + ground_light * 0.08;
    COLOR = vec4(accumulated / max(opacity, 0.0001),
        opacity * carrier_fade * formed * fade * readable
        * clamp(sheet + wake + contact_light, 0.0, 1.0) * COLOR.a);
}
