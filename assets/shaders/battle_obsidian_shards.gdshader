shader_type canvas_item;
render_mode unshaded;

// Local-space obsidian grain. Playback supplies every phase explicitly so pause,
// frame-step, replay and capture never depend on global TIME or screen pixels.
uniform float elapsed = 0.0;
uniform float sweep_phase : hint_range(0.0, 1.0) = 0.0;
uniform float contact_phase : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec2 sweep_dir = vec2(1.0, 0.0);
varying vec2 local_position;

void vertex() {
    // The board camera pans and zooms by changing the board Node2D transform.
    // Local coordinates keep the mineral grain bonded to each shard canvas.
    local_position = VERTEX;
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 31.47 + seed * 19.13);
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
    float value = noise21(p) * 0.55;
    value += noise21(p * 2.07 + vec2(17.3, 5.9)) * 0.28;
    value += noise21(p * 4.19 + vec2(43.1, 29.7)) * 0.12;
    return value + noise21(p * 8.11 + 71.3) * 0.05;
}

void fragment() {
    vec2 direction = length(sweep_dir) > 0.001 ? normalize(sweep_dir) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    vec2 map_position = local_position / max(tile_scale, 1.0);
    vec2 mineral_space = vec2(dot(map_position, direction), dot(map_position, tangent));
    mineral_space += vec2(seed * 7.13, seed * 13.71);

    float coarse = fbm(mineral_space * vec2(3.1, 4.7));
    float micro = noise21(mineral_space * vec2(18.0, 23.0) + seed * 41.0);
    float smoky = fbm(mineral_space * vec2(1.35, 2.05) + vec2(9.7, 21.3));
    float fracture_field = fbm(mineral_space * vec2(6.4, 8.7) + vec2(31.0, 7.0));
    fracture_field += mineral_space.x * 0.73 + mineral_space.y * 0.41;
    float fracture = 1.0 - smoothstep(0.018, 0.060,
        abs(fract(fracture_field * 2.7) - 0.5));

    vec4 base = COLOR;
    float brightness = max(base.r, max(base.g, base.b));
    float face_mask = smoothstep(0.025, 0.085, brightness)
        * (1.0 - smoothstep(0.38, 0.72, brightness));
    float edge_mask = smoothstep(0.56, 0.86, brightness);
    float roughness = mix(0.78, 1.07, coarse * 0.64 + micro * 0.36);
    vec3 color = base.rgb * mix(1.0, roughness, face_mask);

    float warm_inclusion = smoothstep(0.60, 0.82, smoky)
        * smoothstep(0.34, 0.72, coarse) * face_mask;
    color = mix(color, color * vec3(1.20, 0.78, 0.48)
        + vec3(0.026, 0.010, 0.003), warm_inclusion * 0.34);

    float settled_crack = fracture * face_mask
        * mix(0.62, 1.0, smoothstep(0.18, 0.82, sweep_phase));
    color += vec3(0.080, 0.086, 0.090) * settled_crack * 0.42;
    color -= vec3(0.020, 0.018, 0.015) * (1.0 - micro) * face_mask * 0.42;

    // Only a restrained local-space sheen moves across already bright authored edges.
    float sheen = noise21(mineral_space * vec2(5.2, 9.6)
        + direction * (elapsed * 0.08 + contact_phase * 0.16));
    color *= mix(1.0, 0.84 + sheen * 0.12, edge_mask);
    float opacity = mix(0.95, 1.0, micro) * (1.0 - dissipation * 0.04);
    COLOR = vec4(color, base.a * opacity);
}
