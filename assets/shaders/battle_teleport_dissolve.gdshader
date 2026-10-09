shader_type canvas_item;
render_mode unshaded;

// Explicit playback time keeps pausing and long frames deterministic. Texture
// texels work equally for whole textures and atlas-backed character frames.
uniform float dissolve_amount : hint_range(0.0, 1.0) = 0.0;
uniform float radiance : hint_range(0.0, 1.0) = 0.0;
uniform vec4 edge_color : source_color = vec4(0.46, 0.79, 1.0, 1.0);

float hash(vec2 p) {
    return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

void fragment() {
    vec4 base = COLOR;
    vec2 pixel = UV / TEXTURE_PIXEL_SIZE;
    // Small crystalline tiles and thin horizontal seams suggest folded space.
    float crystal = hash(floor(pixel / 5.0));
    float band = hash(vec2(floor(pixel.y / 3.0), 19.0));
    float field = crystal * 0.78 + band * 0.22;
    float threshold = mix(-0.12, 1.12, dissolve_amount);
    float visible = smoothstep(threshold - 0.045, threshold + 0.045, field);
    float edge = (1.0 - smoothstep(0.02, 0.18, abs(field - threshold)))
        * smoothstep(0.0, 0.08, dissolve_amount)
        * (1.0 - smoothstep(0.94, 1.0, dissolve_amount));
    vec3 color = mix(base.rgb, edge_color.rgb, clamp(edge * 0.95 + radiance * 0.32, 0.0, 1.0));
    COLOR = vec4(color, base.a * visible);
}
