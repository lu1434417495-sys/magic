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
uniform vec2 endpoint_ground = vec2(1.0, 0.0);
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

float hash21(vec2 p) {
    p = fract(p * vec2(127.17, 311.71));
    p += dot(p, p.yx + 31.37 + seed * 0.019);
    return fract(p.x * p.y);
}

float value_noise(vec2 p) {
    vec2 cell = floor(p);
    vec2 local = fract(p);
    local = local * local * (3.0 - 2.0 * local);
    float a = hash21(cell);
    float b = hash21(cell + vec2(1.0, 0.0));
    float c = hash21(cell + vec2(0.0, 1.0));
    float d = hash21(cell + vec2(1.0));
    return mix(mix(a, b, local.x), mix(c, d, local.x), local.y);
}

float fbm(vec2 p) {
    float sum = 0.0;
    float amplitude = 0.54;
    mat2 turn = mat2(vec2(0.81, 0.59), vec2(-0.59, 0.81));
    for (int octave = 0; octave < 5; octave++) {
        sum += value_noise(p) * amplitude;
        p = turn * p * 2.03 + vec2(7.1, -4.6);
        amplitude *= 0.49;
    }
    return sum;
}

float soft_disk(float radius, float inner, float outer) {
    return 1.0 - smoothstep(inner, outer, radius);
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

    vec2 center = origin;
    float visibility = 1.0;
    float size = 0.18;
    if (charging) {
        size = mix(0.125, 0.255, smoothstep(0.0, 1.0, p));
    } else if (flying) {
        center = mix(origin, endpoint, fp * fp * (3.0 - 2.0 * fp));
        size = 0.270;
    } else if (missing) {
        center = endpoint + axis * w * p * 0.42;
        size = mix(0.255, 0.11, p);
        visibility = 1.0 - smoothstep(0.22, 1.0, p);
    } else if (fizzing) {
        center = origin + vec2(0.0, w * p * 0.11);
        size = mix(0.205, 0.07, p);
        visibility = 1.0 - smoothstep(0.0, 1.0, p);
    } else {
        float implosion = smoothstep(0.0, 0.22, p);
        center = endpoint;
        size = mix(0.265, 0.042, implosion);
        visibility = 1.0 - smoothstep(0.16, 0.34, p);
    }

    vec2 q = (world_position - center) / w;
    vec2 flow_coord = q / max(size, 0.025);
    float slow_time = elapsed * 0.72;
    float flow_a = fbm(flow_coord * 1.75 + vec2(slow_time, -slow_time * 0.63));
    float flow_b = fbm(flow_coord.yx * 2.15 + vec2(-slow_time * 0.48, slow_time * 0.86) + 9.7);
    vec2 warped = q + (vec2(flow_a, flow_b) - 0.5) * size * 0.34;
    float along = dot(warped, axis);
    float across = dot(warped, tangent);
    float ellipsoid = length(vec2(along / max(size * 1.18, 0.01),
        across / max(size * 0.93, 0.01)));
    float edge_noise = (fbm(flow_coord * 2.9 - vec2(slow_time * 0.55, slow_time * 0.37)) - 0.5) * 0.32;
    float noisy_radius = ellipsoid + edge_noise;

    float outer_volume = soft_disk(noisy_radius, 0.58, 1.58) * visibility;
    float body_volume = soft_disk(noisy_radius, 0.28, 1.05) * visibility;
    float azimuth = atan(across, along);
    float spiral_wave = 0.5 + 0.5 * sin(azimuth * 3.0 - ellipsoid * 9.0 + elapsed * 5.1
        + flow_a * 3.2);
    float ribbon_breakup = smoothstep(0.26, 0.72,
        fbm(vec2(azimuth * 1.8 + elapsed * 0.34, ellipsoid * 4.6 - elapsed * 0.65)));
    float ribbon_width = mix(0.08, 0.25, ribbon_breakup);
    float wrapped_ribbon = (1.0 - smoothstep(ribbon_width, ribbon_width + 0.18,
        abs(spiral_wave - 0.5)))
        * smoothstep(0.42, 0.72, ellipsoid)
        * (1.0 - smoothstep(1.02, 1.42, ellipsoid))
        * mix(0.22, 1.0, ribbon_breakup)
        * mix(0.38, 1.0, smoothstep(-0.72, 0.56, across / max(size, 0.02)))
        * visibility;

    vec2 core_offset = (-axis * 0.115 - tangent * 0.15) * size;
    vec2 core_q = q - core_offset;
    float core_noise = (fbm(core_q / max(size, 0.025) * 4.0 + vec2(slow_time * 1.3)) - 0.5)
        * size * 0.16;
    float core_radius = length(vec2(dot(core_q, axis) * 0.88, dot(core_q, tangent) * 1.18))
        + core_noise;
    float colored_core = (1.0 - smoothstep(size * 0.15, size * 0.54, core_radius)) * visibility;
    vec2 highlight_offset = core_q + axis * size * 0.11 + tangent * size * 0.08;
    float bright_core = (1.0 - smoothstep(size * 0.045, size * 0.20,
        length(highlight_offset))) * visibility;
    float pearl_halo = (1.0 - smoothstep(size * 0.20, size * 0.61, core_radius))
        * visibility * (0.72 + 0.28 * sin(elapsed * 7.0 + flow_b * 3.0));

    float orbit_dust = 0.0;
    if (charging || flying || missing) {
        for (int mote_index = 0; mote_index < 9; mote_index++) {
            float fi = float(mote_index);
            float identity = hash21(vec2(fi * 2.17 + 0.3, seed * 0.031 + 5.7));
            float age = fract(elapsed * (0.48 + identity * 0.16) + identity);
            float life = sin(age * 3.14159) * visibility;
            float angle = identity * 6.28318 + elapsed * (0.72 + fi * 0.035);
            vec2 offset = tangent * sin(angle) * size * (1.18 + identity * 0.72)
                + axis * cos(angle) * size * (0.76 + identity * 0.38);
            if (flying || missing)
                offset += -axis * age * (0.30 + identity * 0.30);
            vec2 mote_delta = q - offset;
            float mote_glow = exp(-length(mote_delta) * (68.0 + identity * 32.0));
            orbit_dust += mote_glow * life * (0.55 + identity * 0.45);
        }
    }

    float tail = 0.0;
    float tail_haze = 0.0;
    if (flying || missing) {
        float tail_along = dot(q, axis);
        float tail_across = dot(q, tangent);
        float tail_window = smoothstep(-1.12, -0.72, tail_along)
            * (1.0 - smoothstep(-0.02, 0.14, tail_along));
        float tail_fade = smoothstep(-1.08, -0.10, tail_along) * visibility;
        float wave_one = sin(tail_along * 12.0 - elapsed * 7.4) * 0.060;
        float wave_two = sin(tail_along * 8.5 + elapsed * 5.3 + 1.7) * 0.086;
        float wave_three = sin(tail_along * 17.0 - elapsed * 4.1 + 3.2) * 0.042;
        float ribbon_one = exp(-abs(tail_across - wave_one) * 25.0);
        float ribbon_two = exp(-abs(tail_across + wave_two) * 22.0);
        float ribbon_three = exp(-abs(tail_across - wave_three - 0.032) * 31.0);
        float breakup = 0.58 + fbm(vec2(tail_along * 6.0 - elapsed * 1.7,
            tail_across * 9.0 + elapsed * 0.8)) * 0.55;
        tail = (ribbon_one * 0.92 + ribbon_two * 0.66 + ribbon_three * 0.48)
            * tail_window * tail_fade * breakup;
        tail_haze = exp(-abs(tail_across) * 6.2) * tail_window * tail_fade
            * (0.40 + flow_b * 0.42);
    }

    float mist = 0.0;
    float mist_body = 0.0;
    float motes = 0.0;
    float compression_flash = 0.0;
    float angular_noise = 0.0;
    if (impacting) {
        vec2 impact_q = (world_position - endpoint) / w;
        float radius = length(impact_q);
        float release = smoothstep(0.11, 0.82, p);
        float mist_radius = mix(0.055, 0.54, release);
        angular_noise = fbm(vec2(atan(impact_q.y, impact_q.x) * 1.8,
            radius * 8.0 - elapsed * 1.5) + vec2(seed * 0.013));
        float irregular_radius = radius + (angular_noise - 0.5) * 0.095 * release;
        mist = exp(-abs(irregular_radius - mist_radius) * 6.2)
            * smoothstep(0.10, 0.28, p) * (1.0 - smoothstep(0.58, 1.0, p));
        mist_body = (1.0 - smoothstep(mist_radius * 0.28, mist_radius * 1.22, irregular_radius))
            * smoothstep(0.08, 0.34, p) * (1.0 - smoothstep(0.42, 1.0, p))
            * (0.30 + angular_noise * 0.48);

        compression_flash = exp(-length(impact_q * vec2(0.84, 1.12)) * 8.2)
            * (1.0 - smoothstep(0.04, 0.24, p));
        for (int spark_index = 0; spark_index < 14; spark_index++) {
            float fi = float(spark_index);
            float identity = hash21(vec2(fi * 3.17 + 1.2, seed * 0.023 + 8.4));
            float birth = identity * 0.13;
            float age = (p - birth) / max(1.0 - birth, 0.01);
            float spark_life = smoothstep(0.0, 0.035, age)
                * (1.0 - smoothstep(0.66, 1.0, age));
            float angle = fi * 2.399963 + identity * 0.72;
            vec2 ray = vec2(cos(angle), sin(angle));
            float speed = 0.46 + identity * 0.38;
            vec2 spark_center = ray * age * speed
                + vec2(-ray.y, ray.x) * sin(age * 3.14159) * (identity - 0.5) * 0.17;
            vec2 spark_delta = impact_q - spark_center;
            float spark_long = dot(spark_delta, ray);
            float spark_cross = dot(spark_delta, vec2(-ray.y, ray.x));
            float spark_shape = exp(-abs(spark_cross) * 105.0 - abs(spark_long) * 39.0);
            motes += spark_shape * spark_life * (0.68 + identity * 0.46);
        }
    }

    float flight_ease = fp * fp * (3.0 - 2.0 * fp);
    vec2 ground_center = source_ground;
    if (flying)
        ground_center = mix(source_ground, endpoint_ground, flight_ease);
    else if (missing)
        ground_center = endpoint_ground + axis * w * p * 0.42;
    else if (impacting)
        ground_center = endpoint_ground;
    vec2 ground_q = (world_position - ground_center) / w * vec2(1.0, 3.15);
    float ground_radius = length(ground_q);
    float ground_phase = charging ? smoothstep(0.0, 0.7, p) * 0.48
        : (flying ? 0.58 : (missing ? visibility * 0.34
        : (impacting ? (1.0 - smoothstep(0.50, 1.0, p)) * 0.82 : visibility * 0.24)));
    float ground_texture = 0.62 + 0.38 * fbm(ground_q * 5.0 + vec2(elapsed * 0.22, seed * 0.01));
    float ground_light = (1.0 - smoothstep(0.05, 0.48, ground_radius))
        * ground_phase * ground_texture;

    vec3 deep_violet = vec3(0.115, 0.028, 0.34);
    vec3 rich_violet = vec3(0.43, 0.12, 1.08);
    vec3 electric_blue = vec3(0.12, 0.57, 1.31);
    vec3 cool_cyan = vec3(0.28, 1.16, 1.43);
    vec3 warm_magenta = vec3(1.28, 0.34, 1.02);
    vec3 core_light = vec3(1.52, 1.18, 1.68);
    if (shielded > 0.5 || blocked > 0.5) {
        rich_violet = mix(rich_violet, vec3(0.20, 0.67, 1.22), 0.58);
        warm_magenta = mix(warm_magenta, vec3(0.60, 1.05, 1.42), 0.64);
    }

    float color_flow = clamp(flow_a * 0.58 + spiral_wave * 0.34 + tail * 0.18, 0.0, 1.0);
    vec3 color = mix(deep_violet, rich_violet,
        clamp(body_volume + mist_body * 0.62, 0.0, 1.0));
    color = mix(color, electric_blue, color_flow * 0.56 + tail_haze * 0.28);
    color += cool_cyan * (wrapped_ribbon * 0.50 + tail * 0.50 + mist * 0.30
        + orbit_dust * 0.48);
    color += warm_magenta
        * (body_volume * (1.0 - color_flow) * 0.24 + mist * angular_noise * 0.18);
    color += electric_blue * colored_core * 0.58;
    color += core_light * (bright_core * 0.88 + pearl_halo * 0.22
        + compression_flash * 0.92 + motes * 0.86 + orbit_dust * 0.54);
    float airborne_mask = clamp(outer_volume + body_volume + wrapped_ribbon + bright_core
        + pearl_halo + orbit_dust + tail_haze + tail + compression_flash
        + mist_body + mist + motes, 0.0, 1.0);
    float ground_mix = smoothstep(0.0, 0.015, ground_light)
        * (1.0 - smoothstep(0.0, 0.08, airborne_mask));
    color = mix(color, vec3(0.13, 0.34, 0.72), ground_mix);
    color *= tint;

    float alpha = outer_volume * 0.23 + body_volume * 0.55 + wrapped_ribbon * 0.29
        + colored_core * 0.48 + bright_core * 0.48 + pearl_halo * 0.18 + orbit_dust * 0.46
        + tail_haze * 0.21 + tail * 0.39 + compression_flash * 0.52
        + mist_body * 0.24 + mist * 0.35 + motes * 0.68 + ground_light * 0.24;
    float carrier_edge = smoothstep(0.0, 0.025, carrier_uv.x)
        * smoothstep(0.0, 0.025, carrier_uv.y)
        * smoothstep(0.0, 0.025, 1.0 - carrier_uv.x)
        * smoothstep(0.0, 0.025, 1.0 - carrier_uv.y);
    COLOR = vec4(color, min(alpha, 0.88) * carrier_edge * COLOR.a);
}
