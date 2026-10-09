shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float wave : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec3 tint = vec3(0.88, 0.58, 0.24);
uniform vec2 radial_dir = vec2(1.0, 0.0);
uniform vec2 map_origin = vec2(0.0);
uniform float tile_scale = 96.0;
varying vec2 strata_uv;

void vertex() {
    strata_uv = (VERTEX / max(tile_scale, 1.0) - vec2(-0.48, -0.28))
        / vec2(0.96, 0.47);
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32 + seed * 0.013);
    return fract(p.x * p.y);
}

float noise21(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
        mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0)), f.x), f.y);
}

float fbm(vec2 p) {
    float n = noise21(p) * 0.56;
    p = p * 2.07 + vec2(13.7, 5.1);
    n += noise21(p) * 0.29;
    return n + noise21(p * 2.13 + vec2(2.4, 17.9)) * 0.15;
}

float rotated_ellipse(vec2 p, vec2 center, vec2 scale, float angle) {
    float cs = cos(angle);
    float sn = sin(angle);
    vec2 q = p - center;
    q = vec2(q.x * cs - q.y * sn, q.x * sn + q.y * cs) / scale;
    return length(q);
}

// Several separated ridges keep the effect porous. The cell carrier only
// clips drawing; its rectangular or diamond boundary is never made visible.
float ridge_field(vec2 p) {
    float erosion = (fbm(p * 5.7 + seed * 0.19) - 0.5) * 0.34;
    float a = 1.0 - smoothstep(0.70 + erosion, 1.02,
        rotated_ellipse(p, vec2(-0.31, -0.07), vec2(0.53, 0.23), -0.18));
    float b = 1.0 - smoothstep(0.65 - erosion * 0.55, 1.02,
        rotated_ellipse(p, vec2(0.28, 0.03), vec2(0.45, 0.18), 0.22));
    float c = 1.0 - smoothstep(0.62 + erosion * 0.72, 1.01,
        rotated_ellipse(p, vec2(-0.02, 0.25), vec2(0.34, 0.14), -0.08));
    float d = 1.0 - smoothstep(0.60 - erosion, 1.0,
        rotated_ellipse(p, vec2(0.08, -0.29), vec2(0.29, 0.105), 0.31));
    return max(max(a, b), max(c, d));
}

float height_field(vec2 p) {
    float ridges = ridge_field(p);
    float sediment = fbm(p * vec2(3.1, 8.4) + vec2(seed, 2.7));
    float grain = fbm(p * vec2(13.2, 19.7) + seed * 1.7);
    return ridges * clamp(0.42 + sediment * 0.46 + grain * 0.12, 0.0, 1.0);
}

void fragment() {
    vec2 p = (strata_uv - vec2(0.5, 0.54)) * vec2(2.05, 1.56);
    vec2 direction = length(radial_dir) > 0.001 ? normalize(radial_dir) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    vec2 world = map_origin / max(tile_scale, 1.0);
    vec2 projected = vec2(dot(p, direction), dot(p, tangent));
    float h = height_field(p);
    float eps = 0.018;
    vec2 gradient = vec2(height_field(p + vec2(eps, 0.0)) - height_field(p - vec2(eps, 0.0)),
        height_field(p + vec2(0.0, eps)) - height_field(p - vec2(0.0, eps))) / (eps * 2.0);
    vec3 normal = normalize(vec3(-gradient.x * 1.85, -gradient.y * 2.35, 1.0));
    vec3 light_dir = normalize(vec3(-0.48, -0.72, 0.78));
    float light = clamp(dot(normal, light_dir), 0.0, 1.0);
    float self_shadow = smoothstep(0.06, 0.68, h)
        * smoothstep(-0.18, 0.72, dot(gradient, vec2(0.48, 0.72)));

    float coarse = fbm(p * vec2(4.2, 9.6) + world * 0.31 + seed);
    float mineral = fbm(p * vec2(18.0, 27.0) + world * 1.17 + seed * 2.3);
    float sediment_band = 0.5 + 0.5 * sin((p.y + coarse * 0.11) * 45.0 + seed * 0.7);
    vec3 umber = vec3(0.095, 0.045, 0.022);
    vec3 ochre = mix(vec3(0.27, 0.12, 0.045), tint * vec3(0.66, 0.50, 0.30), 0.30);
    vec3 lit_rock = vec3(0.69, 0.39, 0.14);
    vec3 color = mix(umber, ochre, 0.30 + coarse * 0.48);
    color = mix(color, lit_rock, light * (0.22 + sediment_band * 0.18));
    color *= 1.0 - self_shadow * 0.33;
    color += vec3(0.91, 0.60, 0.25) * smoothstep(0.91, 0.985, mineral) * light * 0.23;

    float dark_crack = 1.0 - smoothstep(0.0, 0.025,
        abs(fbm(projected * vec2(2.7, 10.5) + vec2(seed, 4.1)) - 0.51));
    dark_crack *= smoothstep(0.26, 0.68, h);
    color = mix(color, vec3(0.028, 0.012, 0.008), dark_crack * 0.82);
    float front = exp(-pow(projected.x - mix(-0.88, 0.88, wave), 2.0) * 20.0);
    float gold = dark_crack * front * smoothstep(0.30, 0.92, wave);
    color += vec3(1.34, 0.57, 0.055) * gold * (0.38 + contact * 0.22);
    float crystal = smoothstep(0.986, 0.999, mineral + coarse * 0.08)
        * smoothstep(0.24, 0.92, h);
    color += vec3(0.09, 0.94, 0.70) * crystal * (0.36 + light * 0.44);

    float ridge_alpha = smoothstep(0.04, 0.34, h) * (0.39 + coarse * 0.28);
    float shadow = smoothstep(0.05, 0.46, height_field(p - vec2(0.055, 0.075)))
        * (1.0 - smoothstep(0.03, 0.22, h));
    vec3 shadow_color = vec3(0.035, 0.022, 0.018);

    vec2 dust_p = projected - vec2(mix(-0.48, 0.65, wave), 0.0);
    float dust_noise = fbm(dust_p * vec2(3.2, 7.4) + world * 0.43
        + vec2(-elapsed * 0.28, elapsed * 0.09));
    float dust_shape = 1.0 - smoothstep(0.26 + dust_noise * 0.15, 0.82,
        length(dust_p / vec2(0.82, 0.39)));
    float dust_life = sin(clamp(wave * 1.05, 0.0, 1.0) * 3.14159265);
    vec3 dust_color = mix(vec3(0.22, 0.13, 0.075), vec3(0.63, 0.43, 0.24), dust_noise);

    float formed = mix(formation * 0.05, 1.0, wave) * (1.0 - dissipation);
    float dust_alpha = dust_shape * dust_life * (0.08 + dust_noise * 0.13);
    float alpha = max(ridge_alpha, max(shadow * 0.30, dust_alpha)) * formed;
    vec3 composite = color;
    composite = mix(composite, shadow_color, shadow * (1.0 - ridge_alpha) * 0.76);
    composite = mix(composite, dust_color, dust_alpha * (1.0 - ridge_alpha) * 1.8);
    COLOR = vec4(composite, alpha * COLOR.a);
}
