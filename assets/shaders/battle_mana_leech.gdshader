shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float growth : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec3 tint : source_color = vec3(.16, .78, .42);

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

float sac(vec3 p, vec3 center, vec3 scale, float phase) {
    vec3 local = p - center;
    float broad = noise3(local * 3.1 + vec3(phase, elapsed * .13, seed * .041));
    local += (broad - .5) * vec3(.11, .08, .10);
    float envelope = 1.0 - length(local / scale);
    float membrane = noise3(local * 6.2 + vec3(seed * .057, phase, elapsed * .21));
    return clamp((envelope + (membrane - .48) * .14) * 5.2, 0.0, 1.0);
}

float density_at(vec3 p) {
    float pulse = .96 + sin(elapsed * 5.1 + seed * 8.0) * .035;
    p.xy /= pulse;
    float back_left = sac(p, vec3(-.39, .30, .06), vec3(.27, .30, .27), 3.1);
    float tall = sac(p, vec3(-.08, .49, -.10), vec3(.32, .43, .31), 7.7);
    float right = sac(p, vec3(.35, .34, .10), vec3(.25, .35, .27), 12.4);
    float front = sac(p, vec3(.10, .19, .25), vec3(.24, .25, .24), 18.2);
    return max(max(back_left, tall), max(right, front));
}

float projected_sac(vec2 p, vec2 center, vec2 scale, float phase) {
    vec2 local = (p - center) / scale;
    float irregularity = (noise3(vec3(local * 2.6, phase + seed * .031)) - .5) * .13;
    return 1.0 - smoothstep(.82, 1.03, length(local) + irregularity);
}

void fragment() {
    vec2 plane = vec2((UV.x - .5) * 2.35, (.843 - UV.y) * 1.29);
    vec3 accumulated = vec3(0.0);
    float opacity = 0.0;
    float flow_accumulation = 0.0;
    vec3 light_dir = normalize(vec3(-.46, .62, -.64));
    for (int step = 0; step < 15; step++) {
        vec3 p = vec3(plane, -.76 + float(step) * .108);
        float d = density_at(p);
        if (d > .003 && opacity < .985) {
            float shadow = density_at(p + light_dir * .14) * 1.38
                + density_at(p + light_dir * .29) * .78;
            float illumination = exp(-shadow);
            float stream = .5 + .5 * sin(p.y * 15.0 + p.z * 7.0 - elapsed * 3.2
                + noise3(p * 4.1 + seed * .067) * 6.0);
            float flow = smoothstep(.80, .985, stream) * d;
            vec3 deep = vec3(.004, .075, .035);
            vec3 body = mix(deep, tint * vec3(.66, 1.03, .87), .18 + illumination * .66);
            float rim = clamp((density_at(p - light_dir * .075) - d) * 4.0, 0.0, 1.0);
            body += vec3(.12, .68, .36) * rim * .38;
            body += vec3(.50, 1.00, .74) * flow * (.28 + illumination * .34);
            float remaining = 1.0 - opacity;
            float a = 1.0 - exp(-d * .165);
            accumulated += body * a * (1.0 - opacity);
            opacity += a * (1.0 - opacity);
            flow_accumulation += flow * a * remaining;
        }
    }

    float sac_a = projected_sac(plane, vec2(-.39, .30), vec2(.27, .30), 3.1);
    float sac_b = projected_sac(plane, vec2(-.08, .49), vec2(.32, .43), 7.7);
    float sac_c = projected_sac(plane, vec2(.35, .34), vec2(.25, .35), 12.4);
    float sac_d = projected_sac(plane, vec2(.10, .19), vec2(.24, .25), 18.2);
    float projected = max(max(sac_a, sac_b), max(sac_c, sac_d));
    float inner_a = projected_sac(plane, vec2(-.39, .30), vec2(.21, .23), 3.1);
    float inner_b = projected_sac(plane, vec2(-.08, .49), vec2(.25, .34), 7.7);
    float inner_c = projected_sac(plane, vec2(.35, .34), vec2(.19, .27), 12.4);
    float inner_d = projected_sac(plane, vec2(.10, .19), vec2(.18, .19), 18.2);
    float inner = max(max(inner_a, inner_b), max(inner_c, inner_d));
    float membrane = clamp(projected - inner * .72, 0.0, 1.0);

    vec2 edge = smoothstep(vec2(0.0), vec2(.11), UV)
        * smoothstep(vec2(0.0), vec2(.11), vec2(1.0) - UV);
    float carrier_fade = edge.x * edge.y;
    float formed = smoothstep(.04, .66, growth);
    float shed = 1.0 - smoothstep(.30, 1.0, contact);
    float fade = 1.0 - smoothstep(.16, 1.0, dissipation);
    vec3 resolved = accumulated / max(opacity, .0001);
    resolved = mix(resolved, vec3(.006, .11, .052), membrane * .58);
    resolved += vec3(.34, .92, .62) * flow_accumulation * .34;
    resolved = clamp(resolved, vec3(0.0), vec3(.92, 1.0, .94));
    float shaped_alpha = max(min(opacity * 1.12, .84),
        projected * .20 + membrane * .22);
    COLOR = vec4(resolved,
        shaped_alpha * carrier_fade * formed * shed * fade * COLOR.a);
}
