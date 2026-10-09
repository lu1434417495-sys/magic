shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float flight_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec2 origin = vec2(0.0);
uniform vec2 endpoint = vec2(1.0, 0.0);
uniform vec2 source_ground = vec2(0.0);
uniform vec2 target_ground = vec2(1.0, 0.0);
uniform vec2 direction = vec2(1.0, 0.0);
uniform float tile_width = 96.0;
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(1.0);
uniform float critical = 0.0;
uniform float blocked = 0.0;
uniform float shielded = 0.0;

varying vec2 world_position;
varying vec2 carrier_uv;

void vertex() {
    world_position = VERTEX;
    carrier_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
}

float mirror_hash(vec2 p) {
    p = fract(p * vec2(141.17, 329.73));
    p += dot(p, p.yx + 27.41 + seed * 0.017);
    return fract(p.x * p.y);
}

float mirror_noise(vec2 p) {
    vec2 cell = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mirror_hash(cell), mirror_hash(cell + vec2(1.0, 0.0)), f.x),
        mix(mirror_hash(cell + vec2(0.0, 1.0)), mirror_hash(cell + vec2(1.0)), f.x), f.y);
}

vec2 rotate_point(vec2 p, float angle) {
    float c = cos(angle);
    float s = sin(angle);
    return vec2(c * p.x - s * p.y, s * p.x + c * p.y);
}

void fragment() {
    float w = max(tile_width, 1.0);
    vec2 axis = length(direction) > 0.001 ? normalize(direction) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-axis.y, axis.x);
    float p = clamp(phase_progress, 0.0, 1.0);
    float fp = clamp(flight_progress, 0.0, 1.0);
    bool charging = phase < 0.5;
    bool flying = phase >= 0.5 && phase < 1.5;
    bool impacting = phase >= 1.5 && phase < 2.5;
    bool missing = phase >= 2.5 && phase < 3.5;
    bool fizzing = phase >= 3.5;
    float curve_side = mod(floor(seed), 2.0) < 1.0 ? 1.0 : -1.0;

    vec2 packet_center = origin;
    float packet_alpha = 1.0;
    if (flying) {
        float ease = fp * fp * (3.0 - 2.0 * fp);
        packet_center = mix(origin, endpoint, ease)
            + tangent * w * sin(ease * 3.14159) * 0.18 * curve_side;
    } else if (missing) {
        packet_center = endpoint + axis * w * p * 0.36;
        packet_alpha = 1.0 - smoothstep(0.14, 1.0, p);
    } else if (fizzing) {
        packet_center = origin + vec2(0.0, w * p * 0.08);
        packet_alpha = 1.0 - smoothstep(0.0, 1.0, p);
    } else if (impacting) {
        packet_center = endpoint;
        packet_alpha = 1.0 - smoothstep(0.04, 0.42, p);
    }

    vec3 film_accum = vec3(0.0);
    float film_weight = 0.0;
    float film_alpha = 0.0;
    float film_glow = 0.0;
    float film_reflection = 0.0;
    float glass_depth = 0.0;
    for (int index = 0; index < 5; index++) {
        float fi = float(index);
        float lane = fi - 2.0;
        vec2 fragment_center = packet_center;
        float angle = elapsed * (1.15 + fi * 0.16) + fi * 1.37;
        float scale = 0.155 + mod(fi, 2.0) * 0.028;
        if (charging) {
            float orbit = (1.0 - smoothstep(0.0, 1.0, p)) * (0.30 + fi * 0.013);
            fragment_center += axis * cos(angle) * w * orbit
                + tangent * sin(angle) * w * orbit * 0.56;
            angle += p * 1.4;
            scale *= mix(0.62, 1.0, p);
        } else if (flying || missing) {
            fragment_center += -axis * w * abs(lane) * 0.055
                + tangent * w * lane * 0.058;
            angle += lane * 0.11;
        } else if (impacting) {
            float spread = smoothstep(0.02, 0.76, p);
            vec2 ray = vec2(cos(fi * 2.399963 + 0.3), sin(fi * 2.399963 + 0.3));
            fragment_center += ray * w * spread * (0.22 + fi * 0.024)
                + vec2(0.0, w * p * p * (0.040 + fi * 0.009));
            scale *= mix(1.08, 0.48, p);
        }

        vec2 local = rotate_point((world_position - fragment_center) / w, -angle);
        local.y += local.x * local.x * (1.9 + fi * 0.12) * sign(lane == 0.0 ? 1.0 : lane);
        float lens = length(vec2(local.x / scale, local.y / (scale * 0.34)));
        float undulation = (mirror_noise(local / max(scale, 0.02) * 2.6
            + vec2(elapsed * 0.42, fi * 3.1)) - 0.5) * 0.24;
        float soft_face = 1.0 - smoothstep(0.54, 1.24, lens + undulation);
        float soft_rim = exp(-abs(lens - 0.84) * 6.4) * 0.82;
        float back_face = (1.0 - smoothstep(0.54, 1.20,
            length(vec2((local.x + scale * 0.09) / scale,
            (local.y + scale * 0.035) / (scale * 0.36))))) * 0.72;
        float fragment_visibility = packet_alpha;
        if (impacting)
            fragment_visibility *= 1.0 - smoothstep(0.54, 1.0, p);
        float thickness = local.x / max(scale, 0.02) * 0.45
            + local.y / max(scale, 0.02) * 0.72 + elapsed * 0.28 + fi * 0.19;
        vec3 spectrum = 0.63 + 0.48
            * cos(6.28318 * (thickness + vec3(0.00, 0.33, 0.67)));
        float facet = smoothstep(-0.62, 0.62,
            local.x / max(scale, 0.02) + local.y / max(scale * 0.34, 0.02));
        vec3 deep_glass = mix(vec3(0.055, 0.20, 0.48), vec3(0.38, 0.12, 0.56), facet);
        vec3 film = mix(deep_glass, spectrum * vec3(0.92, 1.02, 1.14),
            0.34 + mirror_noise(local * 12.0 + fi) * 0.24);
        float depth_weight = back_face * 0.34;
        float surface_weight = soft_face * 0.56 + soft_rim * 0.40;
        film_accum += (deep_glass * depth_weight + film * surface_weight)
            * fragment_visibility;
        film_weight += (depth_weight + surface_weight) * fragment_visibility;
        film_alpha += (back_face * 0.18 + soft_face * 0.38 + soft_rim * 0.27)
            * fragment_visibility;
        film_glow += soft_face * soft_rim * fragment_visibility;
        float reflection_band = exp(-pow((local.y / max(scale, 0.01) + 0.08
            - sin(elapsed * 0.9 + fi) * 0.035) / 0.065, 2.0));
        float reflection_break = 0.32 + 0.68 * pow(0.5 + 0.5
            * sin(local.x / max(scale, 0.01) * 4.3 + fi + elapsed * 1.2), 2.0);
        film_reflection += reflection_band * soft_face * reflection_break * fragment_visibility;
        glass_depth += back_face * (1.0 - facet * 0.42) * fragment_visibility;
    }

    float path_length = max(distance(origin, endpoint), w * 0.1);
    vec2 path_delta = world_position - origin;
    float path_x = dot(path_delta, axis) / path_length;
    float path_y = dot(path_delta, tangent) / w;
    float curve = sin(clamp(path_x, 0.0, 1.0) * 3.14159) * 0.18 * curve_side;
    float reveal = flying ? fp : (missing ? 1.0 : 0.0);
    float path_window = smoothstep(-0.03, 0.05, path_x)
        * (1.0 - smoothstep(reveal - 0.02, reveal + 0.14, path_x));
    float trail_state = (flying || missing) ? packet_alpha : 0.0;
    float refraction_haze = exp(-abs(path_y - curve) * 8.0) * path_window * trail_state;
    float refraction_core = exp(-abs(path_y - curve
        - sin(path_x * 17.0 - elapsed * 5.0) * 0.026) * 25.0)
        * path_window * trail_state;
    float spectral_band = 0.5 + 0.5 * sin((path_y - curve) * 58.0 + path_x * 8.0 - elapsed * 4.0);
    vec3 trail_spectrum = 0.62 + 0.45
        * cos(6.28318 * (spectral_band + path_x * 0.25 + vec3(0.00, 0.33, 0.67)));

    float impact_haze = 0.0;
    float impact_spark = 0.0;
    float mirror_dust = 0.0;
    if (impacting) {
        vec2 impact_q = (world_position - endpoint) / w;
        float radius = length(impact_q * vec2(1.0, 1.16));
        float release = smoothstep(0.06, 0.78, p);
        float bloom_radius = mix(0.05, 0.48, release);
        float warped_radius = radius + (mirror_noise(impact_q * 7.0 - elapsed * 0.7) - 0.5) * 0.07;
        impact_haze = exp(-abs(warped_radius - bloom_radius) * 7.0)
            * smoothstep(0.04, 0.24, p) * (1.0 - smoothstep(0.58, 1.0, p));
        impact_spark = exp(-radius * 12.0) * (1.0 - smoothstep(0.02, 0.22, p));
        for (int dust_index = 0; dust_index < 18; dust_index++) {
            float fi = float(dust_index);
            float identity = mirror_hash(vec2(fi * 2.71 + 0.8, seed * 0.029 + 6.1));
            float birth = identity * 0.18;
            float age = (p - birth) / max(1.0 - birth, 0.01);
            float life = smoothstep(0.0, 0.04, age)
                * (1.0 - smoothstep(0.66, 1.0, age));
            float angle = fi * 2.399963 + identity * 0.84;
            vec2 ray = vec2(cos(angle), sin(angle));
            vec2 dust_center = ray * age * (0.27 + identity * 0.36)
                + vec2(-ray.y, ray.x) * sin(age * 3.14159) * 0.12;
            vec2 dust_delta = impact_q - dust_center;
            float fleck = exp(-abs(dot(dust_delta, ray)) * 47.0
                - abs(dot(dust_delta, vec2(-ray.y, ray.x))) * 105.0);
            mirror_dust += fleck * life * (0.58 + identity * 0.52) * (1.0 + critical * 0.28);
        }
    }

    float ground_ease = fp * fp * (3.0 - 2.0 * fp);
    vec2 ground_center = source_ground;
    if (flying) {
        ground_center = mix(source_ground, target_ground, ground_ease)
            + tangent * w * sin(ground_ease * 3.14159) * 0.18 * curve_side;
    } else if (missing) {
        ground_center = target_ground + axis * w * p * 0.36;
    } else if (impacting) {
        ground_center = target_ground;
    }
    vec2 ground_q = (world_position - ground_center) / w * vec2(1.0, 3.15);
    float ground_phase = charging ? smoothstep(0.0, 0.72, p) * 0.30
        : (flying ? 0.42 : (missing ? packet_alpha * 0.26
        : (impacting ? (1.0 - smoothstep(0.55, 1.0, p)) * 0.65 : packet_alpha * 0.18)));
    float ground_sheen = (1.0 - smoothstep(0.05, 0.56, length(ground_q))) * ground_phase;

    vec3 film_color = film_accum / max(film_weight, 0.001);
    film_color = mix(film_color, vec3(0.045, 0.18, 0.42),
        clamp(glass_depth / max(film_weight, 0.001), 0.0, 1.0) * 0.20);
    float film_layer = min(film_alpha, 0.92);
    float trail_layer = refraction_haze * 0.34 + refraction_core * 0.48;
    float impact_layer = impact_haze * 0.38 + impact_spark * 0.48 + mirror_dust * 0.54;
    float ground_layer = ground_sheen * 0.34;
    float color_weight = film_layer + trail_layer + impact_layer + ground_layer;
    vec3 color = (film_color * film_layer
        + trail_spectrum * trail_layer
        + vec3(0.30, 0.72, 1.18) * impact_haze * 0.38
        + vec3(0.92, 0.42, 1.12) * (impact_spark * 0.48 + mirror_dust * 0.54)
        + vec3(0.13, 0.36, 0.64) * ground_layer) / max(color_weight, 0.001);
    float narrow_glint = min(film_glow, 1.0) * (0.055 + critical * 0.025)
        + impact_spark * 0.10 + mirror_dust * 0.06;
    color += vec3(0.28, 0.24, 0.40) * narrow_glint;
    color += vec3(0.75, 0.94, 1.16) * min(film_reflection * 0.64, 0.76);
    if (shielded > 0.5 || blocked > 0.5)
        color = mix(color, vec3(0.58, 1.02, 1.43), 0.38);
    color *= tint;

    float alpha = min(film_alpha, 0.72) + refraction_haze * 0.20 + refraction_core * 0.30
        + impact_haze * 0.31 + impact_spark * 0.52 + mirror_dust * 0.63
        + ground_sheen * 0.18;
    float carrier_edge = smoothstep(0.0, 0.024, carrier_uv.x)
        * smoothstep(0.0, 0.024, carrier_uv.y)
        * smoothstep(0.0, 0.024, 1.0 - carrier_uv.x)
        * smoothstep(0.0, 0.024, 1.0 - carrier_uv.y);
    COLOR = vec4(color, min(alpha, 0.82) * carrier_edge * COLOR.a);
}
