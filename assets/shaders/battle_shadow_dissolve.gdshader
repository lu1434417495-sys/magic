shader_type canvas_item;
render_mode unshaded;

// The player owns the material instance. No TIME means pause, skip and cancellation
// reproduce exactly the same phase, including AtlasTexture/region sprites.
uniform float dissolve_amount : hint_range(0.0, 1.0) = 0.0;
uniform vec4 edge_color : source_color = vec4(0.30, 0.20, 0.40, 0.68);
uniform float noise_scale : hint_range(0.01, 0.2) = 0.055;
uniform float seed = 0.0;

float hash(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float noise(vec2 p) {
    vec2 cell = floor(p);
    vec2 fraction = fract(p);
    vec2 curve = fraction * fraction * (3.0 - 2.0 * fraction);
    return mix(mix(hash(cell), hash(cell + vec2(1.0, 0.0)), curve.x),
               mix(hash(cell + vec2(0.0, 1.0)), hash(cell + vec2(1.0)), curve.x), curve.y);
}

void fragment() {
    // Fragment COLOR already includes sampled sprite alpha and instance modulation.
    vec4 base = COLOR;
    vec2 texel = UV / TEXTURE_PIXEL_SIZE;
    vec2 p = texel * noise_scale + vec2(seed * 1.37, seed * 0.71);
    float field = noise(p) * 0.65 + noise(p * 2.07) * 0.25 + noise(p * 4.13) * 0.10;
    float threshold = mix(-0.08, 1.08, dissolve_amount);
    float visible = smoothstep(threshold - 0.035, threshold + 0.035, field);
    float rim = (1.0 - smoothstep(0.025, 0.11, abs(field - threshold)))
        * smoothstep(0.0, 0.07, dissolve_amount)
        * (1.0 - smoothstep(0.92, 1.0, dissolve_amount));
    vec3 color = mix(base.rgb, edge_color.rgb, rim * edge_color.a);
    COLOR = vec4(color, base.a * visible);
}
