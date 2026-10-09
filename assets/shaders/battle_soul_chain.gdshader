shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float travel : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float link_index = 0.0;
uniform float link_count = 1.0;
uniform vec3 tint : source_color = vec3(.16, .88, .43);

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
    float gather = smoothstep(0.0, 1.0, travel);
    float rise = smoothstep(.10, .88, contact);
    float flow = noise21(vec2(p.x * 7.0 - elapsed * 1.7,
        p.y * 9.0 + seed * .031));
    float coarse = noise21(vec2(p.x * 2.8 + link_index * .17,
        p.y * 4.2 - elapsed * .62));
    float center = abs(p.y - .62 + rise * .18
        - sin(p.x * 10.0 + elapsed * 1.9 + seed) * .055);
    // The quad is only a carrier. Fade all four edges and erode its vertical
    // silhouette with two differently moving noise fields so no straight
    // material boundary can survive as a visible green strip.
    vec2 edge_pair = smoothstep(vec2(0.0), vec2(.075, .20), p)
        * smoothstep(vec2(0.0), vec2(.075, .20), vec2(1.0) - p);
    float carrier_fade = edge_pair.x * edge_pair.y;
    float ragged_radius = .27 + (coarse - .5) * .10 + (flow - .5) * .075;
    float organic_envelope = 1.0 - smoothstep(ragged_radius * .66,
        max(ragged_radius, .16), center);
    float ribbon = 1.0 - smoothstep(.07 + coarse * .025, .32, center);
    float outer_soul = 1.0 - smoothstep(.20, .48, center);
    float tongues = smoothstep(.46, .84, flow + (1.0 - p.y) * .22) * ribbon;
    float broken = step(.16 + rise * .46,
        hash21(floor(vec2(p.x * 15.0 + link_index, p.y * 8.0))));
    float floor_haze = exp(-pow(p.y - .76, 2.0) * 42.0)
        * (1.0 - smoothstep(.02, .50, abs(p.x - .5)));
    vec3 shadow = vec3(.008, .055, .024);
    vec3 green = mix(vec3(.025, .32, .13), tint, .58);
    vec3 color = mix(shadow, green, coarse * .64 + tongues * .38);
    color += vec3(.018, .22, .075) * outer_soul * (.24 + flow * .28);
    color += vec3(.46, 1.18, .68) * tongues * (.42 + rise * .26);
    color += vec3(.76, 1.30, .88) * floor_haze * (.18 + gather * .24);
    float torn_wisp = smoothstep(.34, .76,
        noise21(vec2(p.x * 13.0 + elapsed * .74,
            p.y * 6.0 - elapsed * 1.35 + seed * .019)));
    float alpha = (ribbon * (.34 + tongues * .42)
        + outer_soul * (.07 + torn_wisp * .10) + floor_haze * .15)
        * gather * (1.0 - dissipation);
    alpha *= mix(.72, 1.0, broken);
    alpha *= carrier_fade * organic_envelope;
    alpha *= 1.0 - rise * .54;
    COLOR = vec4(color, alpha * COLOR.a);
}
