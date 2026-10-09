shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float growth : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float detonated : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec3 tint : source_color = vec3(.86, .16, .025);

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
    float n = noise3(p) * 0.54;
    p = p * 2.07 + vec3(8.7, 13.2, 3.6);
    n += noise3(p) * 0.29;
    p = p * 2.13 + vec3(3.4, 6.1, 16.8);
    return n + noise3(p) * 0.17;
}

float ellipsoid(vec3 p, vec3 center, vec3 scale) {
    return 1.0 - length((p - center) / scale);
}

float density_at(vec3 p) {
    float flutter = noise3(p * vec3(2.2, 3.4, 2.5)
        + vec3(elapsed * .33, -elapsed * .82, elapsed * .16) + seed * .031);
    p.x += (flutter - .5) * .15;
    p.z += (noise3(p * 2.8 + seed * .047) - .5) * .12;

    float base = ellipsoid(p, vec3(.00, .10, .00), vec3(.73, .19, .64));
    float left = ellipsoid(p, vec3(-.29, .34, .07), vec3(.31, .38, .31));
    float crown = ellipsoid(p, vec3(.00, .47, -.08), vec3(.34, .53, .34));
    float right = ellipsoid(p, vec3(.32, .31, .11), vec3(.28, .35, .29));
    float pocket = ellipsoid(p, vec3(.13, .18, -.22), vec3(.30, .28, .28));
    float envelope = max(max(base, left), max(max(crown, right), pocket));
    float folds = turbulence(p * vec3(2.8, 3.5, 2.7) + vec3(11.0, 4.0, 7.0));
    float erosion = contact * .44 + dissipation * .72;
    return clamp((envelope + (folds - .48) * .64 - .02 - erosion) * 3.15, 0.0, 1.0);
}

void fragment() {
    vec2 plane = vec2((UV.x - .5) * 2.30, (.836 - UV.y) * 1.34);
    vec3 accumulated = vec3(0.0);
    float opacity = 0.0;
    vec3 light_dir = normalize(vec3(-.44, .58, -.68));
    for (int step = 0; step < 15; step++) {
        vec3 p = vec3(plane, -.78 + float(step) * .108);
        float d = density_at(p);
        if (d > .004 && opacity < .985) {
            float shadow = density_at(p + light_dir * .18) * 1.32
                + density_at(p + light_dir * .36) * .72;
            float illumination = exp(-shadow);
            float lower_heat = 1.0 - smoothstep(.02, .68, p.y);
            vec3 smoke_red = vec3(.055, .006, .003);
            vec3 orange_body = mix(vec3(.48, .025, .004), tint * vec3(1.20, 1.04, .66),
                illumination);
            vec3 body = mix(smoke_red, orange_body, .26 + illumination * .66);
            body += vec3(1.00, .31, .022) * lower_heat * (.22 + illumination * .32);
            body += vec3(1.00, .78, .22) * lower_heat * illumination * .24;
            float rim = clamp((density_at(p - light_dir * .10) - d) * 3.2, 0.0, 1.0);
            body += vec3(.92, .16, .012) * rim * .42;
            float a = 1.0 - exp(-d * .205);
            accumulated += body * a * (1.0 - opacity);
            opacity += a * (1.0 - opacity);
        }
    }

    vec2 edge = smoothstep(vec2(0.0), vec2(.105), UV)
        * smoothstep(vec2(0.0), vec2(.105), vec2(1.0) - UV);
    float carrier_fade = edge.x * edge.y;
    float ignition = detonated * (1.0 - smoothstep(.48, 1.0, contact));
    float flash = 1.0 + exp(-contact * 10.0) * .18;
    float fade = 1.0 - smoothstep(.18, 1.0, dissipation);
    vec3 resolved = clamp(accumulated / max(opacity, .0001), vec3(0.0), vec3(1.0));
    COLOR = vec4(resolved,
        min(opacity * 1.18, .91) * carrier_fade * ignition * flash * fade * COLOR.a);
}
