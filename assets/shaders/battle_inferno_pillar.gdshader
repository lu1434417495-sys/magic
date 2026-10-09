shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float rise : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec3 tint : source_color = vec3(1.0, 0.23, 0.025);

float hash3(vec3 p) {
    p = fract(p * .1031);
    p += dot(p, p.yzx + 33.33 + seed * .017);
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
    float n = noise3(p) * .56;
    n += noise3(p * 2.07 + vec3(11.7, 4.2, 8.6)) * .29;
    return n + noise3(p * 4.13 + vec3(3.4, 16.8, 6.1)) * .15;
}

float flame_lobe(vec3 p, float center, float height, float width, float phase) {
    float normalized_y = p.y / max(height, .01);
    float active = 1.0 - smoothstep(height - .05, height + .025, p.y);
    float taper = width * pow(max(0.0, 1.0 - normalized_y), .68);
    taper *= .82 + turbulence(p * vec3(2.8, 4.1, 2.2) + phase) * .32;
    float sway = sin(p.y * (8.0 + phase) - elapsed * (4.8 + phase * .31)
        + p.z * 2.4 + seed * .019) * width * (.16 + normalized_y * .48);
    float split = (noise3(vec3(p.y * 5.6, p.z * 2.1, phase + seed * .011)) - .5)
        * width * normalized_y * .52;
    float lateral = abs(p.x - center - sway - split);
    return (1.0 - smoothstep(taper * .55, max(taper, .006), lateral)) * active;
}

float density_at(vec3 p) {
    float variant_a = noise3(vec3(seed * .021, 1.7, 4.3));
    float variant_b = noise3(vec3(seed * .037, 7.1, 2.9));
    float main = flame_lobe(p, mix(-.05, .05, variant_a),
        mix(.76, .98, variant_b), mix(.32, .40, variant_a), 1.3);
    float left = flame_lobe(p, mix(-.34, -.24, variant_b),
        mix(.43, .67, variant_a), mix(.17, .24, variant_b), 3.7);
    float right = flame_lobe(p, mix(.23, .36, variant_a),
        mix(.52, .78, variant_b), mix(.16, .25, variant_a), 5.9);
    float rear = flame_lobe(p, mix(-.17, .15, variant_b),
        mix(.31, .54, variant_a), mix(.11, .18, variant_b), 8.1);
    float volume = max(max(main, left), max(right, rear));
    float folds = turbulence(p * vec3(3.1, 4.8, 2.7)
        + vec3(seed * .013, -elapsed * 1.9, 7.4));
    float base_break = mix(.58 + folds * .34, 1.0, smoothstep(.035, .19, p.y));
    volume *= base_break;
    float erosion = (folds - .46) * .72 - dissipation * .82;
    return clamp((volume + erosion - .08) * 2.2, 0.0, 1.0);
}

void fragment() {
    vec2 plane = vec2((UV.x - .5) * 2.05, 1.0 - UV.y);
    float reveal = 1.0 - smoothstep(rise - .12, rise + .045, plane.y);
    vec3 accumulated = vec3(0.0);
    float opacity = 0.0;
    for (int step = 0; step < 13; step++) {
        vec3 p = vec3(plane, -.92 + float(step) * .153);
        float d = density_at(p) * reveal;
        if (d > .003 && opacity < .985) {
            float shadow = density_at(p + vec3(-.07, .055, -.18)) * .88
                + density_at(p + vec3(-.14, .11, -.37)) * .40;
            float illumination = exp(-shadow);
            float core_heat = pow(smoothstep(.72, .97, d), 2.4) * (1.0 - plane.y * .58);
            vec3 outer = mix(vec3(.16, .008, .003), vec3(.80, .105, .008),
                illumination * .68);
            vec3 body = mix(outer, tint * vec3(1.02, .78, .46), smoothstep(.24, .76, d) * .52);
            body += vec3(1.18, .48, .055) * smoothstep(.48, .88, d) * .27;
            body += vec3(1.20, .92, .42) * core_heat * .34;
            float rim = clamp((density_at(p - vec3(-.06, .05, -.14)) - d) * 3.4, 0.0, 1.0);
            body += vec3(1.06, .20, .010) * rim * .56;
            float a = 1.0 - exp(-d * .19);
            accumulated += body * a * (1.0 - opacity);
            opacity += a * (1.0 - opacity);
        }
    }

    float ground_glow = exp(-pow((UV.x - .5) / .29, 2.0)
        - pow((UV.y - .91) / .060, 2.0));
    ground_glow *= .23 + exp(-contact * 8.0) * step(.001, contact) * .28;
    float smoke_noise = turbulence(vec3(plane.x * 2.2, plane.y * 2.7 - elapsed * .42, seed * .017));
    float smoke_envelope = exp(-pow(plane.x / .52, 2.0)
        - pow((plane.y - .78) / .34, 2.0));
    float smoke = smoothstep(.60, .84, smoke_noise) * smoke_envelope
        * smoothstep(.32, .82, rise) * (1.0 - dissipation);
    vec3 fire_color = accumulated / max(opacity, .0001);
    fire_color = fire_color / (vec3(1.0) + fire_color * .24);
    fire_color += vec3(.96, .24, .025) * ground_glow;
    fire_color = mix(fire_color, vec3(.12, .075, .065), smoke * .68);
    vec2 edge = smoothstep(vec2(0.0), vec2(.12), UV)
        * smoothstep(vec2(0.0), vec2(.14), vec2(1.0) - UV);
    float bottom_noise = turbulence(vec3(plane.x * 4.1, seed * .021, 2.7));
    float bottom_feather = smoothstep(-.015, .075 + bottom_noise * .055, plane.y);
    float alpha = (opacity * bottom_feather + ground_glow * .16 + smoke * .24) * edge.x * edge.y;
    alpha *= 1.0 - smoothstep(.10, 1.0, dissipation);
    COLOR = vec4(fire_color, min(alpha, .97) * COLOR.a);
}
