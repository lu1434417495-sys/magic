shader_type canvas_item;
render_mode unshaded;

uniform vec4 glow_color : source_color = vec4(0.96, 0.76, 0.36, 1.0);
uniform float card_aspect = 1.15;

void fragment() {
    vec2 center = vec2(0.5, 0.16);
    vec2 delta = UV - center;
    delta.x *= card_aspect;
    float dist = length(delta);

    vec3 top_ink = vec3(0.036, 0.048, 0.068);
    vec3 bottom_ink = vec3(0.018, 0.025, 0.038);
    vec3 base = mix(top_ink, bottom_ink, smoothstep(0.0, 1.0, UV.y));

    float core_glow = exp(-dist * dist * 5.6);
    float broad_glow = exp(-dist * dist * 1.45);
    vec3 lit = base + glow_color.rgb * (broad_glow * 0.125 + core_glow * 0.145);

    float r1 = 1.0 - smoothstep(0.0, 0.0042, abs(dist - 0.19));
    float r2 = 1.0 - smoothstep(0.0, 0.0038, abs(dist - 0.34));
    float r3 = 1.0 - smoothstep(0.0, 0.0036, abs(dist - 0.51));
    float r4 = 1.0 - smoothstep(0.0, 0.0034, abs(dist - 0.70));
    float rings = r1 * 0.85 + r2 * 0.65 + r3 * 0.45 + r4 * 0.28;

    float axis_x = 1.0 - smoothstep(0.0, 0.0032, abs(delta.x));
    float axis_y = 1.0 - smoothstep(0.0, 0.0032, abs(delta.y));
    float axis_mask = smoothstep(0.08, 0.16, dist) * (1.0 - smoothstep(0.36, 0.64, dist));
    float axes = (axis_x + axis_y) * axis_mask * 0.30;

    float edge_fade = smoothstep(0.0, 0.08, UV.x) * smoothstep(0.0, 0.08, 1.0 - UV.x)
        * smoothstep(0.0, 0.06, UV.y) * smoothstep(0.0, 0.14, 1.0 - UV.y);

    vec3 filigree = mix(vec3(0.86, 0.71, 0.43), glow_color.rgb, 0.35);
    lit += filigree * (rings * 0.065 + axes * 0.048) * edge_fade;

    vec2 edge_delta = (UV - vec2(0.5)) * 2.0;
    float edge_vignette = smoothstep(0.58, 1.40, length(edge_delta));
    lit *= (1.0 - edge_vignette * 0.24);

    COLOR = vec4(lit, 0.98);
}
