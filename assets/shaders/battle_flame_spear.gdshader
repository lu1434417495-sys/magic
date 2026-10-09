shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float travel : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float segment_index = 0.0;
uniform float segment_count = 1.0;
uniform vec3 tint : source_color = vec3(1.0, 0.34, 0.05);

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32 + seed * .017);
    return fract(p.x * p.y);
}

float noise21(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
        mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0)), f.x), f.y);
}

void fragment() {
    vec2 p = UV;
    float delay = segment_index / max(segment_count, 1.0) * .34;
    float local_travel = smoothstep(delay, min(1.0, delay + .24), travel);
    float head = mix(-.05, 1.06, local_travel);
    float tail = head - mix(.18, .88, local_travel);
    float along = smoothstep(tail - .06, tail + .04, p.x)
        * (1.0 - smoothstep(head - .05, head + .015, p.x));
    float flame_noise = noise21(vec2(p.x * 12.0 - elapsed * 10.0,
        p.y * 8.0 + seed * .07));
    float waviness = sin(p.x * 31.0 - elapsed * 18.0 + seed) * .035
        + (flame_noise - .5) * .10;
    float distance_to_core = abs(p.y - .5 - waviness * (1.0 - p.x * .35));
    float outer = 1.0 - smoothstep(.11, .47, distance_to_core);
    float halo = 1.0 - smoothstep(.24, .52, distance_to_core);
    float body = along * outer;
    float core = along * (1.0 - smoothstep(.015, .085, distance_to_core));
    float hammered = smoothstep(.34, .72, flame_noise) * body;
    float spear_tip = smoothstep(.55, .98, p.x / max(head, .001))
        * (1.0 - smoothstep(.01, .31, distance_to_core));
    float cooling = smoothstep(.0, 1.0, dissipation);
    float ablation = smoothstep(.12, .82, contact)
        * smoothstep(.62, .95, noise21(p * vec2(29.0, 17.0) + elapsed * 3.0));
    vec3 ember = vec3(.48, .018, .006);
    vec3 hot = mix(tint, vec3(1.28, .73, .16), hammered);
    vec3 color = mix(ember, hot, outer);
    color += vec3(1.34, 1.18, .77) * core * (1.0 + spear_tip * .55);
    color += vec3(1.12, .18, .012) * ablation * .48;
    color += vec3(.92, .075, .008) * halo * (.18 + flame_noise * .22);
    float alpha = (body * 1.02 + halo * .24 + core * .78 + spear_tip * .48)
        * local_travel * (1.0 - cooling);
    alpha *= 1.0 - ablation * .58;
    COLOR = vec4(color, alpha * COLOR.a);
}
