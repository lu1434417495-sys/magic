shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float rise : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec3 tint : source_color = vec3(0.10, 0.70, 1.0);

float hash21(vec2 p) {
	p = fract(p * vec2(132.3, 417.1));
	p += dot(p, p + 29.4 + seed * 0.013);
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
	float value = noise21(p) * 0.58;
	value += noise21(p * 2.13 + 7.2) * 0.28;
	value += noise21(p * 4.37 + 19.1) * 0.14;
	return value;
}

void fragment() {
	vec2 p = UV;
	float variant = hash21(vec2(floor(seed * 0.31), 2.7));
	float phase = elapsed * 18.0 + seed * 0.17;
	float longitudinal = p.x * 9.0;
	float center = 0.5 + sin(longitudinal * 1.3 + phase * 0.22) * 0.012;
	center += (noise21(vec2(p.x * 13.0 - elapsed * 7.0, seed)) - 0.5) * 0.035;
	float d = abs(p.y - center);

	float turbulence = fbm(vec2(p.x * 11.0 - elapsed * 5.5, p.y * 8.0 + seed));
	float envelope_width = mix(0.22, 0.29, variant) + (turbulence - 0.5) * 0.075;
	float envelope = 1.0 - smoothstep(envelope_width - 0.075, envelope_width, d);
	envelope *= smoothstep(0.23, 0.58, turbulence + (envelope_width - d) * 1.9);

	float sheath_width = 0.105 + turbulence * 0.035;
	float sheath = 1.0 - smoothstep(sheath_width, sheath_width + 0.075, d);
	float core_wobble = sin(longitudinal * 2.7 - phase * 0.78) * 0.012;
	float core = 1.0 - smoothstep(0.025, 0.075, abs(p.y - center - core_wobble));
	float hot_core = 1.0 - smoothstep(0.008, 0.031, abs(p.y - center - core_wobble));

	float coil_offset = 0.105 + sin(longitudinal * 0.55 + seed) * 0.018;
	float helix = sin(longitudinal * 4.35 - phase) * coil_offset;
	float helix_back = sin(longitudinal * 4.35 - phase + 3.14159) * coil_offset;
	float coil_a = 1.0 - smoothstep(0.012, 0.035, abs(p.y - center - helix));
	float coil_b = 1.0 - smoothstep(0.012, 0.035, abs(p.y - center - helix_back));
	float front_a = smoothstep(-0.18, 0.16, cos(longitudinal * 4.35 - phase));
	float front_b = smoothstep(-0.18, 0.16, cos(longitudinal * 4.35 - phase + 3.14159));
	float coils = coil_a * mix(0.28, 1.0, front_a) + coil_b * mix(0.28, 1.0, front_b);

	float cell = floor(p.x * 17.0);
	float fork_gate = step(0.64, hash21(vec2(cell, floor(elapsed * 9.0) + seed)));
	float fork_side = step(0.5, hash21(vec2(cell + 31.0, seed))) * 2.0 - 1.0;
	float fork_origin = (cell + 0.5) / 17.0;
	float fork_dx = p.x - fork_origin;
	float fork_line = center + fork_side * (0.055 + abs(fork_dx) * 2.8);
	float fork = (1.0 - smoothstep(0.006, 0.022, abs(p.y - fork_line)));
	fork *= fork_gate * (1.0 - smoothstep(0.0, 0.075, abs(fork_dx))) * step(d, 0.29);

	float lit_length = 1.0 - smoothstep(rise - 0.02, rise + 0.10, p.x);
	float compression_head = exp(-pow((p.x - rise) / 0.075, 2.0));
	float end_fade = smoothstep(0.0, 0.045, p.x) * (1.0 - smoothstep(0.955, 1.0, p.x));
	float edge_fade = 1.0 - smoothstep(0.32, 0.49, abs(p.y - 0.5));
	float flash = exp(-contact * 15.0) * step(0.001, contact);

	vec3 outer_color = mix(vec3(0.12, 0.20, 0.86), vec3(0.44, 0.12, 0.92), turbulence);
	vec3 sheath_color = max(tint, vec3(0.06, 0.55, 0.95));
	vec3 color = outer_color * envelope * 0.78;
	color += sheath_color * sheath * 0.92;
	color += vec3(0.26, 0.82, 1.42) * coils * 0.78;
	color += vec3(0.40, 0.74, 1.46) * fork;
	color += vec3(0.72, 1.18, 1.38) * core * 1.08;
	color += vec3(1.30, 1.42, 1.48) * hot_core * 1.38;
	color += vec3(0.50, 0.90, 1.36) * compression_head * envelope * 0.82;
	color += vec3(0.34, 0.72, 1.30) * flash * envelope * 0.24;

	float alpha = envelope * 0.48 + sheath * 0.44 + core * 0.78 + hot_core * 0.88;
	alpha += coils * 0.46 + fork * 0.52 + compression_head * envelope * 0.31;
	alpha *= lit_length * end_fade * edge_fade * (1.0 - smoothstep(0.04, 1.0, dissipation));
	COLOR = vec4(color, min(alpha, 1.0) * COLOR.a);
}
