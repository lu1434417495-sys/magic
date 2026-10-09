shader_type canvas_item;
render_mode unshaded;

// A shallow, ray-marched cloud bank. All motion is driven by the seekable player.
uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float discharge : hint_range(0.0, 1.0) = 0.0;
uniform vec2 tear_direction = vec2(1.0, 0.0);

float hash3(vec3 p) {
    p = fract(p * 0.1031);
    p += dot(p, p.yzx + 33.33);
    return fract((p.x + p.y) * p.z);
}

float noise3(vec3 p) {
    vec3 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mix(hash3(i), hash3(i + vec3(1,0,0)), f.x),
                   mix(hash3(i + vec3(0,1,0)), hash3(i + vec3(1,1,0)), f.x), f.y),
               mix(mix(hash3(i + vec3(0,0,1)), hash3(i + vec3(1,0,1)), f.x),
                   mix(hash3(i + vec3(0,1,1)), hash3(i + vec3(1,1,1)), f.x), f.y), f.z);
}

float turbulence(vec3 p) {
    float n = noise3(p) * 0.52;
    p = p * 2.07 + vec3(11.3, 7.1, 3.8);
    n += noise3(p) * 0.27;
    p = p * 2.03 + vec3(5.2, 17.1, 9.8);
    n += noise3(p) * 0.14;
    return n + noise3(p * 2.09) * 0.07;
}

float density(vec3 p) {
    vec3 wind = vec3(elapsed * 0.11, elapsed * -0.025, elapsed * 0.06);
    float broad = noise3(p * 2.3 + wind);
    vec3 warped = p + (broad - 0.5) * vec3(0.2, 0.22, 0.12);
    float envelope = 1.0 - length(warped / vec3(1.62, 0.57, 0.73));
    float billows = turbulence(p * 4.2 + wind + vec3(12.4, 3.7, 9.2));
    float erosion = (1.0 - formation) * 0.43 + dissipation * 0.46;
    return clamp((envelope + (billows - 0.48) * 0.88 - 0.07 - erosion) * 3.5, 0.0, 1.0);
}

void fragment() {
    vec2 plane = (UV - 0.5) * vec2(3.8, 1.65);
    vec2 wind_axis = length(tear_direction) > 0.001
        ? normalize(tear_direction) : vec2(1.0, 0.0);
    vec2 cross_axis = vec2(-wind_axis.y, wind_axis.x);
    float torn_side = sign(dot(plane, cross_axis)
        + sin(plane.x * 2.7 + plane.y * 3.3) * 0.12);
    plane -= wind_axis * dissipation * (0.38 + abs(dot(plane, wind_axis)) * 0.09);
    plane -= cross_axis * torn_side * dissipation * 0.52;
    vec3 rgb = vec3(0.0);
    float opacity = 0.0;
    vec3 light_dir = normalize(vec3(-0.5, -0.65, -0.7));
    for (int step = 0; step < 20; step++) {
        vec3 p = vec3(plane, -0.85 + float(step) * 0.085);
        float d = density(p);
        if (d > 0.005 && opacity < 0.99) {
            float shadow = density(p + light_dir * 0.19) * 1.8
                         + density(p + light_dir * 0.42) * 1.2;
            float illumination = exp(-shadow);
            vec3 body = mix(vec3(0.045, 0.061, 0.087), vec3(0.43, 0.48, 0.54), illumination);
            // Lightning illuminates the cloud from within, strongest at its lower folds.
            float internal_light = exp(-length((p - vec3(-0.26, 0.27, 0.1)) * vec3(1.3, 2.2, 1.0)) * 2.0)
                                 + exp(-length((p - vec3(0.66, 0.18, 0.05)) * vec3(2.0, 2.5, 1.0)) * 2.7) * 0.55;
            body += vec3(0.36, 0.52, 0.84) * discharge * internal_light * 1.8;
            float a = 1.0 - exp(-d * 0.72);
            rgb += body * a * (1.0 - opacity);
            opacity += a * (1.0 - opacity);
        }
    }
    float visibility = smoothstep(0.0, 0.28, formation)
        * (1.0 - smoothstep(0.58, 1.0, dissipation));
    COLOR = vec4(rgb / max(opacity, 0.0001), opacity * visibility);
}
