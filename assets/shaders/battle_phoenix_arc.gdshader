shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float rise : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec3 tint : source_color = vec3(1.0, 0.36, 0.035);

float hash21(vec2 p) {
	p = fract(p * vec2(123.4, 345.6));
	p += dot(p, p + 42.3 + seed * 0.021);
	return fract(p.x * p.y);
}

float curved_feather(vec2 p, vec2 root, vec2 control, vec2 tip, float width, float phase) {
	float closest = 10.0;
	float best_t = 0.0;
	vec2 previous = root;
	for (int sample = 1; sample <= 8; sample++) {
		float t = float(sample) / 8.0;
		float inverse = 1.0 - t;
		vec2 point = root * inverse * inverse + control * 2.0 * inverse * t + tip * t * t;
		vec2 segment = point - previous;
		float along = clamp(dot(p - previous, segment) / max(dot(segment, segment), 0.00001), 0.0, 1.0);
		float distance_to_curve = length(p - previous - segment * along);
		if (distance_to_curve < closest) {
			closest = distance_to_curve;
			best_t = (float(sample - 1) + along) / 8.0;
		}
		previous = point;
	}
	float taper = width * mix(1.0, 0.18, pow(best_t, 0.74));
	float barb = (hash21(vec2(floor(best_t * 9.0) + phase, seed * 0.013)) - 0.5) * width * 0.18;
	return 1.0 - smoothstep(max(0.002, taper + barb - 0.012), taper + barb + 0.014, closest);
}

void fragment() {
	vec2 p = UV;
	vec2 root = vec2(0.5, 0.59);
	float variant = hash21(vec2(seed * 0.017, 4.1));
	float variant_b = hash21(vec2(seed * 0.031, 8.7));
	float span = mix(0.90, 1.06, variant);
	float flap = sin(elapsed * 7.2 + seed * 0.031) * 0.022;

	// Flight feathers attach along each wing, leaving a distinct trailing fringe.
	float l0 = curved_feather(p, root, vec2(0.16, 0.49 + flap),
		vec2(0.5 - 0.43 * span, 0.11 + flap), 0.045, 1.0);
	float l1 = curved_feather(p, vec2(0.27, 0.44 + flap), vec2(0.10, 0.46 + flap),
		vec2(0.045, 0.28 + flap), 0.031, 2.0);
	float l2 = curved_feather(p, vec2(0.33, 0.50 + flap), vec2(0.15, 0.59 + flap),
		vec2(0.085, 0.45 + flap), 0.034, 3.0);
	float l3 = curved_feather(p, vec2(0.40, 0.56 + flap), vec2(0.27, 0.68 + flap),
		vec2(0.18, 0.61 + flap), 0.035, 4.0);
	float r0 = curved_feather(p, root, vec2(0.84, 0.49 - flap),
		vec2(0.5 + 0.43 * span, 0.12 - flap), 0.047, 5.0);
	float r1 = curved_feather(p, vec2(0.73, 0.44 - flap), vec2(0.90, 0.46 - flap),
		vec2(0.955, 0.29 - flap), 0.031, 6.0);
	float r2 = curved_feather(p, vec2(0.67, 0.50 - flap), vec2(0.85, 0.59 - flap),
		vec2(0.915, 0.46 - flap), 0.034, 7.0);
	float r3 = curved_feather(p, vec2(0.60, 0.56 - flap), vec2(0.73, 0.68 - flap),
		vec2(0.82, 0.62 - flap), 0.035, 8.0);

	float primary = max(l0, r0);
	float secondary = max(max(l1, l2), max(r1, r2));
	float covert = max(l3, r3);
	float chest = 1.0 - smoothstep(0.035, 0.092, length((p - root) * vec2(1.20, 0.69)));
	float neck = curved_feather(p, root, vec2(0.51, 0.44), vec2(0.48, 0.39), 0.034, 14.0);
	float head = 1.0 - smoothstep(0.019, 0.033, length((p - vec2(0.48, 0.39)) * vec2(1.0, 1.10)));
	float beak = curved_feather(p, vec2(0.49, 0.388), vec2(0.53, 0.393), vec2(0.55, 0.405), 0.014, 15.0);
	float tail = curved_feather(p, root + vec2(0.0, 0.055), vec2(0.38, 0.83),
		vec2(0.43, 0.97), 0.040, 10.0);
	tail = max(tail, curved_feather(p, root + vec2(0.005, 0.06), vec2(0.61, 0.78),
		vec2(0.56, 0.97), 0.034, 11.0));
	float bird_body = max(chest, max(neck, max(head, beak)));
	float wing = max(max(primary, secondary), max(covert, max(bird_body, tail)));

	float extent = length((p - root) * vec2(1.0, 0.82)) / 0.62;
	float reveal = smoothstep(extent - 0.15, extent + 0.08, rise);
	float left_quill = curved_feather(p, root, vec2(0.16, 0.49 + flap), vec2(0.5 - 0.43 * span, 0.11 + flap), 0.008, 12.0);
	float right_quill = curved_feather(p, root, vec2(0.84, 0.49 - flap), vec2(0.5 + 0.43 * span, 0.12 - flap), 0.008, 13.0);
	float quills = max(left_quill, right_quill);
	float radial = clamp(length(p - root) / 0.58, 0.0, 1.0);
	float flame_noise = hash21(floor(p * vec2(31.0, 25.0) + elapsed * vec2(-5.0, 2.0)));
	float fray = smoothstep(0.78, 0.96, flame_noise) * wing;
	float flash = exp(-contact * 10.0) * step(0.001, contact);

	vec3 deep_root = vec3(0.42, 0.025, 0.008);
	vec3 ember_red = vec3(0.90, 0.13, 0.012);
	vec3 orange_tip = min(max(tint, vec3(0.88, 0.22, 0.025)), vec3(1.0, 0.62, 0.18));
	vec3 muted_gold = vec3(1.02, 0.68, 0.20);
	vec3 color = mix(deep_root, ember_red, smoothstep(0.08, 0.55, radial));
	color = mix(color, orange_tip, smoothstep(0.46, 0.94, radial) * 0.72);
	color = mix(color, vec3(0.46, 0.018, 0.006), primary * 0.10);
	color = mix(color, muted_gold, smoothstep(0.60, 0.98, radial) * 0.32);
	color = mix(color, muted_gold, (covert * 0.22 + quills * 0.46 + fray * 0.18));
	color = mix(color, vec3(1.08, 0.82, 0.34), bird_body * (0.38 + flash * 0.18));
	color /= vec3(1.0) + color * 0.20;

	float separation = primary * 0.72 + secondary * 0.82 + covert * 0.76;
	float glow = (1.0 - smoothstep(0.10, 0.27, length((p - root) * vec2(1.0, 0.74)))) * 0.16;
	float alpha = (min(separation, 0.90) + bird_body * 0.88 + tail * 0.72 + quills * 0.30 + fray * 0.16 + glow) * reveal;
	alpha *= 1.0 - smoothstep(0.08, 1.0, dissipation);
	COLOR = vec4(color, min(alpha, 0.91) * COLOR.a);
}
