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
uniform vec3 tint : source_color = vec3(0.50, 0.30, 1.0);

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 41.71 + seed * .021);
    return fract(p.x * p.y);
}

float sd_segment(vec2 p, vec2 a, vec2 b) {
    vec2 pa = p - a;
    vec2 ba = b - a;
    float h = clamp(dot(pa, ba) / max(dot(ba, ba), .00001), 0.0, 1.0);
    return length(pa - ba * h);
}

void fragment() {
    vec2 p = UV;
    float delay = segment_index / max(segment_count, 1.0) * .22;
    float local_travel = smoothstep(delay, min(1.0, delay + .13), travel);
    float head = mix(-.10, 1.10, local_travel);
    float tail = head - mix(.22, 1.18, local_travel);
    float travel_window = smoothstep(tail - .055, tail + .025, p.x)
        * (1.0 - smoothstep(head - .018, head + .020, p.x));

    float count = max(segment_count, 1.0);
    float global_x = (segment_index + p.x) / count;
    float tail_taper = smoothstep(-.015, .105, global_x);
    float tip_taper = 1.0 - smoothstep(.78, 1.012, global_x);
    float silhouette = tail_taper * tip_taper;
    float breathing = .91 + .09 * sin(global_x * 23.0 + seed * .13);
    float axis = .5
        + sin(global_x * 54.0 - elapsed * 42.0 + seed) * .012
        + sin(global_x * 121.0 + elapsed * 31.0 + seed * .37) * .006;
    float distance_to_axis = abs(p.y - axis);
    float body_width = (.080 + .022 * sin(global_x * 15.0 + seed * .09))
        * silhouette * breathing;
    float shell = 1.0 - smoothstep(body_width, body_width + .025, distance_to_axis);
    float bright_core = 1.0 - smoothstep(body_width * .27,
        body_width * .27 + .018, distance_to_axis);
    float hot_thread = 1.0 - smoothstep(.006, .020, distance_to_axis);
    float halo = (1.0 - smoothstep(body_width + .015,
        body_width + .34, distance_to_axis)) * silhouette;

    vec2 q = vec2(p.x, p.y - .5);
    float forks = 0.0;
    float fork_glow = 0.0;
    for (int i = 0; i < 3; i++) {
        float fi = float(i);
        float anchor = .16 + hash21(vec2(seed + fi * 17.0, segment_index)) * .63;
        float side = mod(fi + segment_index, 2.0) < 1.0 ? -1.0 : 1.0;
        float reach = .18 + hash21(vec2(seed * .31, fi + segment_index)) * .20;
        vec2 a = vec2(anchor, 0.0);
        vec2 elbow = vec2(anchor + (hash21(vec2(fi, seed)) - .5) * .12,
            side * reach * .46);
        vec2 b = elbow + vec2((hash21(vec2(seed + 9.0, fi)) - .5) * .18,
            side * reach * .54);
        float primary = sd_segment(q, a, elbow);
        float secondary = sd_segment(q, elbow, b);
        forks = max(forks, 1.0 - smoothstep(.010, .028, min(primary, secondary)));
        fork_glow = max(fork_glow,
            1.0 - smoothstep(.025, .115, min(primary, secondary)));
    }

    float flash_off = 1.0 - smoothstep(.12, .72, contact);
    float strobe = .80 + .20 * smoothstep(.18, .82,
        sin(elapsed * 71.0 + seed * .61) * .5 + .5);
    float energy = local_travel * travel_window * flash_off * (1.0 - dissipation);
    float edge_fade = smoothstep(.006, .045, p.x) * smoothstep(.006, .045, 1.0 - p.x)
        * smoothstep(.006, .055, p.y) * smoothstep(.006, .055, 1.0 - p.y);
    vec3 deep = vec3(.075, .018, .24);
    vec3 violet = max(tint, vec3(.42, .24, .98));
    vec3 color = deep * halo * .72;
    color += violet * (halo * .42 + shell * .88 + fork_glow * .30);
    color += vec3(.34, .64, 1.26) * (bright_core * 1.06 + forks * .82);
    color += vec3(1.05, 1.12, 1.30) * hot_thread * strobe * 1.18;
    color = clamp(color, vec3(0.0), vec3(1.0));
    float alpha = energy * edge_fade * (halo * .20 + shell * .74
        + bright_core * .62 + hot_thread * .38 + fork_glow * .18 + forks * .52);
    alpha = clamp(alpha, 0.0, .88);
    COLOR = vec4(color, alpha * COLOR.a);
}
