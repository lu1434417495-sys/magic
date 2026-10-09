shader_type canvas_item;
render_mode unshaded, blend_mix;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_width = 96.0;
uniform vec3 tint : source_color = vec3(0.30, 0.78, 1.0);
uniform vec2 direction = vec2(1.0, 0.0);
uniform vec2 origin = vec2(0.0);
uniform vec2 aim = vec2(0.0);
uniform vec2 endpoint = vec2(0.0);
uniform vec2 cluster_center = vec2(0.0);
uniform vec2 ground_center = vec2(0.0);
uniform float assembly : hint_range(0.0, 1.0) = 0.0;
uniform float scatter : hint_range(0.0, 1.0) = 0.0;
uniform float cluster_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float dust_alpha : hint_range(0.0, 1.0) = 1.0;
uniform float impact_strength : hint_range(0.0, 1.0) = 0.0;
uniform float hit = 1.0;
uniform float blocked = 0.0;
uniform float shielded = 0.0;
uniform float critical = 0.0;
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);

varying vec2 local_position;
varying vec2 carrier_uv;

void vertex() {
    local_position = VERTEX;
    carrier_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
}

float hash11(float value) {
    return fract(sin(value * 91.731 + seed * 0.137) * 43758.5453);
}

float hash21(vec2 p) {
    p = fract(p * vec2(153.17, 317.73));
    p += dot(p, p.yx + 29.41 + seed * 0.019);
    return fract(p.x * p.y);
}

float value_noise(vec2 p) {
    vec2 cell = floor(p);
    vec2 f = fract(p);
    vec2 blend = f * f * (3.0 - 2.0 * f);
    float a = hash21(cell);
    float b = hash21(cell + vec2(1.0, 0.0));
    float c = hash21(cell + vec2(0.0, 1.0));
    float d = hash21(cell + vec2(1.0, 1.0));
    return mix(mix(a, b, blend.x), mix(c, d, blend.x), blend.y);
}

float fbm(vec2 p) {
    float sum = 0.0;
    float weight = 0.56;
    for (int octave = 0; octave < 4; octave++) {
        sum += value_noise(p) * weight;
        p = p * 2.07 + vec2(5.2, 8.3);
        weight *= 0.47;
    }
    return sum;
}

float soft_window(float value, float low, float high, float feather) {
    return smoothstep(low - feather, low + feather, value)
        * (1.0 - smoothstep(high - feather, high + feather, value));
}

void fragment() {
    float w = max(tile_width, 1.0);
    vec2 axis = normalize(direction + vec2(0.0001, 0.0001));
    vec2 normal = vec2(-axis.y, axis.x);
    vec3 deep_ice = mix(vec3(0.018, 0.17, 0.39), tint * vec3(0.06, 0.34, 0.62), 0.08);
    vec3 glass_blue = mix(vec3(0.045, 0.46, 0.79), tint * vec3(0.10, 0.55, 0.82), 0.08);
    vec3 glass_cyan = vec3(0.11, 0.68, 0.91);
    vec3 prism_violet = mix(vec3(0.23, 0.24, 0.66), vec3(0.14, 0.44, 0.82), shielded * 0.70);
    vec3 reflection = vec3(0.72, 0.96, 1.0);
    vec3 color_sum = vec3(0.0);
    float alpha_sum = 0.0;
    float reflection_signal = 0.0;

    for (int shard_index = 0; shard_index < 11; shard_index++) {
        float fi = float(shard_index);
        float h1 = hash11(fi + 1.3);
        float h2 = hash11(fi + 9.7);
        float h3 = hash11(fi + 17.1);
        float row = floor(fi / 3.0);
        float lane = mod(fi, 3.0) - 1.0;
        float orbit_angle = h1 * 6.2831853;
        vec2 formation = axis * w * (-0.36 + row * 0.225 + (h1 - 0.5) * 0.055)
            + normal * w * (lane * 0.105 + (h2 - 0.5) * 0.035);
        vec2 orbit = vec2(cos(orbit_angle), sin(orbit_angle) * 0.74)
            * w * (0.13 + (1.0 - assembly) * (0.25 + h2 * 0.18));
        vec2 offset = formation;
        if (phase < 0.5) {
            offset = mix(orbit, formation, assembly);
        } else if (phase > 1.5 && phase < 2.5) {
            vec2 ray = axis * cos(orbit_angle) + normal * sin(orbit_angle);
            vec2 inertia = axis * w * (0.05 + h1 * 0.13);
            vec2 fall = vec2(0.0, w * phase_progress * phase_progress * (0.08 + h3 * 0.18));
            offset = mix(formation, ray * w * (0.13 + h2 * 0.43) + inertia + fall, scatter);
        } else if (phase > 2.5 && phase < 3.5) {
            offset = formation * (1.0 + scatter * 0.70)
                + vec2(0.0, w * scatter * scatter * h2 * 0.09);
        } else if (phase > 3.5) {
            vec2 ray = axis * cos(orbit_angle) + normal * sin(orbit_angle);
            offset = mix(formation, ray * w * (0.14 + h2 * 0.40)
                + vec2(0.0, w * scatter * scatter * h3 * 0.16), scatter);
        }

        vec2 shard_center = cluster_center + offset;
        float twist = elapsed * (2.1 + h2 * 2.5) + fi * 1.73;
        float rotation = (h3 - 0.5) * 1.15 + sin(twist) * (0.24 + scatter * 0.52);
        vec2 shard_axis = normalize(axis * cos(rotation) + normal * sin(rotation));
        vec2 shard_normal = vec2(-shard_axis.y, shard_axis.x);
        vec2 delta = local_position - shard_center;
        vec2 q = vec2(dot(delta, shard_axis), dot(delta, shard_normal));
        float size_fade = phase > 1.5 && phase < 2.5 ? mix(1.0, 0.64, scatter) : 1.0;
        float shard_length = w * mix(0.14, 0.235, h2) * size_fade;
        float face = 0.52 + 0.48 * abs(cos(twist));
        float shard_width = w * mix(0.030, 0.058, h3) * face;
        float along = clamp(q.x / shard_length + 0.5, 0.0, 1.0);
        float taper = 0.10 + 0.90 * pow(max(sin(along * 3.14159265), 0.0), 0.56);
        float axial = soft_window(q.x, -shard_length * 0.5,
            shard_length * 0.5, w * 0.016);
        float cross = abs(q.y) / max(shard_width * taper, 0.60);
        float volume = exp(-pow(cross, 1.55)) * axial;
        float rim = exp(-pow(abs(cross - 0.72) / 0.34, 1.40)) * axial;
        float inner = exp(-pow(abs(q.y + shard_width * 0.05)
            / max(shard_width * taper * 0.52, 0.55), 1.46)) * axial;
        float glint_position = fract(elapsed * (0.62 + h1 * 0.31) + h2);
        float glint_band = exp(-pow((along - glint_position) / (0.10 + h3 * 0.05), 2.0));
        float plane = exp(-pow(abs(q.y + shard_width * 0.24)
            / max(shard_width * 0.17, 0.42), 1.36)) * axial;
        plane *= 0.22 + glint_band * (0.72 + 0.28 * abs(sin(twist)));
        float halo = exp(-pow(abs(q.y) / max(shard_width * 2.25, 0.85), 1.22)) * axial;
        float lower_depth = volume * smoothstep(-0.15, 0.72,
            q.y / max(shard_width * taper, 0.60));
        float rim_layer = rim * cluster_alpha * 0.24;
        float volume_layer = volume * cluster_alpha * 0.32;
        float inner_layer = inner * cluster_alpha * 0.18;
        float lower_layer = lower_depth * cluster_alpha * 0.18;
        float plane_layer = plane * cluster_alpha * 0.30;
        float halo_layer = halo * cluster_alpha * 0.040;
        vec3 shard_color = mix(glass_blue, prism_violet, h1 * 0.42);
        color_sum += deep_ice * rim_layer + shard_color * volume_layer
            + glass_cyan * inner_layer + deep_ice * lower_layer
            + reflection * plane_layer + deep_ice * halo_layer;
        alpha_sum += rim_layer + volume_layer + inner_layer + lower_layer
            + plane_layer + halo_layer;
        reflection_signal += plane * cluster_alpha;
    }

    vec2 cluster_delta = local_position - cluster_center;
    vec2 dust_q = vec2(dot(cluster_delta, axis), dot(cluster_delta, normal)) / w;
    float dust_radius = phase > 1.5 && phase < 2.5
        ? 0.16 + phase_progress * (0.44 + critical * 0.07) : 0.34;
    float dust_noise = fbm(dust_q * 6.6 + vec2(-elapsed * 0.48, seed * 0.013));
    float dust = exp(-pow(length(vec2(dust_q.x * 0.78, dust_q.y * 1.14))
        / max(dust_radius, 0.05), 1.28));
    dust *= mix(0.20, 1.0, dust_noise) * dust_alpha;
    float speck_noise = value_noise(vec2(dust_q.x * 22.0 - elapsed * 1.9,
        dust_q.y * 25.0 + seed * 0.027));
    float specks = dust * pow(speck_noise, 8.0);
    float dust_layer = dust * (0.13 + impact_strength * 0.10);
    float speck_layer = specks * (0.20 + impact_strength * 0.13);
    color_sum += mix(deep_ice, glass_cyan, 0.58) * dust_layer + reflection * speck_layer;
    alpha_sum += dust_layer + speck_layer;

    vec2 ground_delta = local_position - ground_center;
    vec2 ground_q = vec2(dot(ground_delta, axis), dot(ground_delta, normal));
    float ground = exp(-2.35 * (pow(ground_q.x / (w * 0.48), 2.0)
        + pow(ground_q.y / (w * 0.115), 2.0)));
    float ground_layer = ground * (cluster_alpha * 0.060 + dust_alpha * 0.040);
    color_sum += deep_ice * ground_layer;
    alpha_sum += ground_layer;

    float edge_fade = smoothstep(0.0, 0.035, carrier_uv.x)
        * smoothstep(0.0, 0.035, carrier_uv.y)
        * smoothstep(0.0, 0.035, 1.0 - carrier_uv.x)
        * smoothstep(0.0, 0.035, 1.0 - carrier_uv.y);
    vec3 resolved_color = color_sum / max(alpha_sum, 0.001);
    resolved_color += reflection * min(reflection_signal * 0.34, 0.58);
    COLOR = vec4(resolved_color, clamp(alpha_sum * edge_fade, 0.0, 0.86));
}
