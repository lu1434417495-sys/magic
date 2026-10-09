shader_type canvas_item;
render_mode unshaded;

// Seekable low fog volume. The player supplies every phase value; TIME is
// deliberately unused so pause, frame-step, and replay stay deterministic.
uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float expansion : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec3 tint : source_color = vec3(0.85, 0.96, 1.0);
uniform vec2 flow_bias = vec2(1.0, 0.0);
uniform vec4 fog_rect = vec4(-1.0, -1.0, 2.0, 2.0);
varying vec2 fog_uv;

void vertex() {
    fog_uv = (VERTEX - fog_rect.xy) / max(fog_rect.zw, vec2(0.001));
}

float hash3(vec3 p) {
    p = fract(p * 0.1031);
    p += dot(p, p.yzx + 33.33 + seed * 0.017);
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
    float n = noise3(p) * 0.53;
    p = p * 2.07 + vec3(11.3, 7.1, 3.8);
    n += noise3(p) * 0.28;
    p = p * 2.03 + vec3(5.2, 17.1, 9.8);
    return n + noise3(p) * 0.19;
}

float fog_density(vec3 p) {
    vec3 wind = vec3(elapsed * -0.13, elapsed * 0.018, elapsed * 0.075);
    float broad = noise3(p * 1.75 + wind + vec3(seed * 0.021));
    vec3 warped = p + (broad - 0.5) * vec3(0.28, 0.17, 0.22);
    float spread = mix(0.16, 1.0, smoothstep(0.0, 1.0, expansion));
    float envelope = 1.0 - length(warped / vec3(1.62 * spread, 0.58, 0.82));
    float billows = turbulence(p * 3.35 + wind + vec3(9.7, 3.1, 14.2));
    float erosion = (1.0 - formation) * 0.17 + dissipation * 0.58;
    return clamp((envelope + (billows - 0.47) * 0.82 - 0.05 - erosion) * 3.2, 0.0, 1.0);
}

void fragment() {
    vec2 plane = (fog_uv - vec2(0.5, 0.58)) * vec2(3.45, 1.72);
    vec3 rgb = vec3(0.0);
    float opacity = 0.0;
    vec3 light_dir = normalize(vec3(-0.42, -0.72, -0.55));

    // A short front-to-back ray march gives the bank real folds and
    // self-shadowing while keeping it shallow enough to expose unit bodies.
    for (int step = 0; step < 16; step++) {
        vec3 p = vec3(plane, -0.88 + float(step) * 0.117);
        float d = fog_density(p);
        if (d > 0.004 && opacity < 0.985) {
            float shadow = fog_density(p + light_dir * 0.20) * 1.45
                         + fog_density(p + light_dir * 0.43) * 0.85;
            float illumination = exp(-shadow);
            float upper_light = 1.0 - smoothstep(-0.48, 0.42, plane.y);
            vec3 dark_fold = vec3(0.15, 0.24, 0.27) * mix(vec3(1.0), tint, 0.42);
            vec3 lit_fold = mix(tint * vec3(0.62, 0.76, 0.80),
                vec3(0.90, 0.98, 1.0), upper_light * 0.62);
            vec3 body = mix(dark_fold, lit_fold,
                clamp(illumination * 0.76 + upper_light * 0.18, 0.0, 1.0));
            float rim = clamp((fog_density(p - light_dir * 0.10) - d) * 2.8, 0.0, 1.0);
            body += vec3(0.34, 0.40, 0.41) * rim;
            body += tint * contact * rim * 0.10;
            float a = 1.0 - exp(-d * 0.135);
            rgb += body * a * (1.0 - opacity);
            opacity += a * (1.0 - opacity);
        }
    }

    // Fade density to zero before every carrier edge so adjacent cells blend
    // as wisps instead of exposing rectangular clipping.
    vec2 edge = smoothstep(vec2(0.0), vec2(0.105), fog_uv)
        * smoothstep(vec2(0.0), vec2(0.105), vec2(1.0) - fog_uv);
    float carrier_fade = edge.x * edge.y;
    float visible = smoothstep(0.0, 0.38, formation + expansion)
        * (1.0 - smoothstep(0.30, 1.0, dissipation));
    float final_opacity = opacity * carrier_fade * visible * (0.48 + expansion * 0.22);
    COLOR = vec4(rgb / max(opacity, 0.0001), final_opacity);
}
