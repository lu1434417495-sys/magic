shader_type canvas_item;
render_mode unshaded;

uniform vec4 shadow_tone : source_color = vec4(0.014, 0.011, 0.016, 1.0);
uniform float left_opacity : hint_range(0.0, 1.0) = 0.92;
uniform float vignette_opacity : hint_range(0.0, 1.0) = 0.28;

void fragment() {
	float left_field = 1.0 - smoothstep(0.16, 0.53, UV.x);

	vec2 edge_distance = min(UV, vec2(1.0) - UV);
	float nearest_edge = min(edge_distance.x, edge_distance.y);
	float edge_field = 1.0 - smoothstep(0.0, 0.12, nearest_edge);

	float veil_alpha = clamp(
		left_field * left_opacity + edge_field * vignette_opacity,
		0.0,
		0.96
	);
	COLOR = vec4(shadow_tone.rgb, veil_alpha * shadow_tone.a);
}
