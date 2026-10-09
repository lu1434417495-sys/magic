shader_type canvas_item;
render_mode unshaded;

// A single storm bank, shaped by lit turbulent folds and icy inclusions.
uniform float elapsed = 0.0;
uniform float formation = 0.0;
uniform float fall = 0.0;
uniform float contact = 0.0;
uniform bool released = false;
uniform vec2 cloud_size = vec2(480.0, 240.0);
varying vec2 cloud_position;

void vertex() {
    cloud_position = VERTEX / max(cloud_size * 0.5, vec2(1.0));
}

float hash3(vec3 p) {
    p = fract(p * 0.1031);
    p += dot(p, p.yzx + 33.33);
    return fract((p.x + p.y) * p.z);
}
float noise3(vec3 p) {
    vec3 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(mix(hash3(i), hash3(i + vec3(1, 0, 0)), f.x),
                   mix(hash3(i + vec3(0, 1, 0)), hash3(i + vec3(1, 1, 0)), f.x), f.y),
               mix(mix(hash3(i + vec3(0, 0, 1)), hash3(i + vec3(1, 0, 1)), f.x),
                   mix(hash3(i + vec3(0, 1, 1)), hash3(i + vec3(1, 1, 1)), f.x), f.y), f.z);
}
float folds(vec3 p) {
    return noise3(p) * 0.54 + noise3(p * 2.07 + vec3(12.7, 3.8, 7.1)) * 0.29
        + noise3(p * 4.31 + vec3(31.3, 9.2, 17.1)) * 0.17;
}
float cloud_density(vec3 p) {
    vec3 flow = vec3(elapsed * 0.12, -elapsed * 0.025, elapsed * 0.055);
    float broad = noise3(p * 2.3 + flow);
    vec3 warped = p + (broad - 0.5) * vec3(0.20, 0.16, 0.12);
    float envelope = 1.0 - length(warped / vec3(1.40, 0.58, 0.68));
    float billow = folds(p * 4.1 + flow + vec3(9.2, 3.7, 12.4));
    return clamp((envelope + (billow - 0.48) * 0.85
        - (1.0 - formation) * 0.42 - contact * 0.42 - 0.06) * 3.4, 0.0, 1.0);
}
void fragment() {
    vec2 plane = cloud_position * vec2(1.75, 0.82);
    vec3 rgb = vec3(0.0);
    float opacity = 0.0;
    vec3 light_dir = normalize(vec3(-0.45, -0.70, -0.65));
    for (int step = 0; step < 18; step++) {
        vec3 p = vec3(plane, -0.78 + float(step) * 0.087);
        float d = cloud_density(p);
        if (d > 0.005 && opacity < 0.99) {
            float shadow = cloud_density(p + light_dir * 0.20) * 1.8
                + cloud_density(p + light_dir * 0.40) * 1.1;
            float illumination = exp(-shadow);
            vec3 body = mix(vec3(0.065, 0.12, 0.19), vec3(0.54, 0.72, 0.77), illumination);
            float ice = pow(noise3(p * 17.0 + elapsed * 0.055), 7.0);
            body += vec3(0.31, 0.63, 0.80) * ice * (0.35 + fall * 0.55);
            float a = 1.0 - exp(-d * 0.67);
            rgb += body * a * (1.0 - opacity);
            opacity += a * (1.0 - opacity);
        }
    }
    float gather = smoothstep(0.12, 0.85, formation);
    float dissipate = released ? exp(-contact * 22.0) : 1.0;
    COLOR = vec4(rgb / max(opacity, 0.0001), opacity * gather * dissipate * 0.83);
}
