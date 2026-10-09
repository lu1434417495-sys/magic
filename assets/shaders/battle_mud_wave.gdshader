shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float rise : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float flow_angle = 0.0;
uniform vec3 tint : source_color = vec3(0.35, 0.31, 0.13);

float hash21(vec2 p) {
	p = fract(p * vec2(127.1, 311.7));
	p += dot(p, p + 31.1 + seed * 0.017);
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
	value += noise21(p * 2.07 + 9.3) * 0.28;
	value += noise21(p * 4.19 + 21.7) * 0.14;
	return value;
}

float wave_surface(float x) {
	float variant_a = hash21(vec2(floor(seed * 0.29), 2.3));
	float variant_b = hash21(vec2(floor(seed * 0.41), 7.9));
	float center = mix(-0.09, 0.08, variant_b);
	float width = mix(0.70, 0.94, variant_a);
	float normalized_x = (x - center) / width;
	float dome = pow(max(0.0, 1.0 - normalized_x * normalized_x), 0.58);
	float height = mix(0.25, 0.40, variant_b);
	float roughness = (noise21(vec2(x * 4.2 + seed * 0.03, -elapsed * 0.55)) - 0.5) * 0.055 * dome;
	float curl_side = step(0.5, variant_a) * 2.0 - 1.0;
	float curl_x = center + curl_side * width * 0.24;
	float curl_lift = exp(-pow((x - curl_x) / (width * 0.25), 2.0)) * mix(0.055, 0.105, variant_a);
	return 0.80 - height * dome - curl_lift + roughness;
}

void fragment() {
	vec2 uv = UV;
	float x = (uv.x - 0.5) * 2.0;
	float y = uv.y;
	float variant_a = hash21(vec2(floor(seed * 0.29), 2.3));
	float variant_b = hash21(vec2(floor(seed * 0.41), 7.9));
	float center = mix(-0.09, 0.08, variant_b);
	float width = mix(0.70, 0.94, variant_a);
	float normalized_x = (x - center) / width;
	float horizontal = 1.0 - smoothstep(0.82, 1.03, abs(normalized_x));
	float surface = wave_surface(x);
	float bottom = 0.84 + (noise21(vec2(x * 3.1, seed * 0.05)) - 0.5) * 0.035;
	float body = smoothstep(surface - 0.018, surface + 0.026, y)
		* (1.0 - smoothstep(bottom - 0.025, bottom + 0.035, y)) * horizontal;

	float curl_side = step(0.5, variant_a) * 2.0 - 1.0;
	float curl_x = center + curl_side * width * 0.24;
	float curl_y = wave_surface(curl_x) + 0.035;
	vec2 curl_position = vec2((x - curl_x) / mix(0.24, 0.34, variant_b),
		(y - curl_y) / mix(0.105, 0.16, variant_a));
	float roll = 1.0 - smoothstep(0.82, 1.04, length(curl_position));
	float curl_cavity = 1.0 - smoothstep(0.30, 0.78,
		length(curl_position - vec2(curl_side * 0.13, 0.30)));
	float volume = max(body, roll * horizontal);

	float surface_left = wave_surface(x - 0.018);
	float surface_right = wave_surface(x + 0.018);
	float slope = (surface_right - surface_left) / 0.036;
	float curved_light = clamp(0.52 - slope * 0.24 - normalized_x * 0.08, 0.24, 0.82);
	float depth = clamp((y - surface) / max(0.06, bottom - surface), 0.0, 1.0);
	float mineral = fbm(vec2(x * 3.8 + seed * 0.025, y * 6.2 - elapsed * 0.22));
	float self_shadow = curl_cavity * roll * 0.44 + smoothstep(0.58, 1.0, depth) * 0.24;

	vec2 direction = vec2(cos(flow_angle), sin(flow_angle));
	vec2 tangent = vec2(-direction.y, direction.x);
	vec2 centered = vec2(x, (y - 0.66) * 2.0);
	float along_flow = dot(centered, direction);
	float across_flow = dot(centered, tangent);
	float flow_noise = fbm(vec2(along_flow * 5.0 - elapsed * 1.8, across_flow * 7.0 + seed * 0.04));
	float wet_ribbon = smoothstep(0.60, 0.84, flow_noise) * volume * (1.0 - depth) * 0.38;
	float lip = (1.0 - smoothstep(0.018, 0.080, abs(y - surface))) * horizontal;
	float wet_lip = lip * smoothstep(0.36, 0.78, mineral);
	float foam = lip * smoothstep(0.88, 0.97,
		noise21(vec2(x * 17.0 - elapsed * 1.2, y * 21.0 + seed * 0.07)));

	float wake_noise = fbm(vec2(along_flow * 3.4 - elapsed * 0.48, across_flow * 5.8 + seed * 0.02));
	float wake_shape = exp(-pow(x / 0.86, 4.0) - pow((y - 0.84) / 0.095, 2.0));
	float wake = wake_shape * smoothstep(0.28, 0.70, wake_noise) * 0.30;
	float flash = exp(-contact * 8.0) * step(0.001, contact);

	vec3 dark_mud = vec3(0.10, 0.065, 0.023);
	vec3 deep_brown = vec3(0.35, 0.25, 0.10);
	vec3 clay = min(max(tint, vec3(0.52, 0.39, 0.17)), vec3(0.62, 0.47, 0.22));
	vec3 color = mix(dark_mud, deep_brown, curved_light);
	color = mix(color, clay, mineral * 0.38 + curved_light * 0.25);
	color *= 1.0 - self_shadow;
	float roll_rim = exp(-pow((length(curl_position) - 0.77) / 0.16, 2.0))
		* (1.0 - smoothstep(-0.45, 0.65, curl_position.y)) * roll;
	color = mix(color, vec3(0.73, 0.59, 0.30), wet_lip * 0.52 + wet_ribbon * 0.40 + roll_rim * 0.52);
	color = mix(color, vec3(0.68, 0.67, 0.38), foam * 0.42);
	color += vec3(0.23, 0.25, 0.09) * flash * lip * 0.10;

	float reveal = smoothstep(uv.x - 0.18, uv.x + 0.10, rise);
	float edge = smoothstep(0.0, 0.075, uv.x) * (1.0 - smoothstep(0.925, 1.0, uv.x));
	edge *= smoothstep(0.0, 0.065, uv.y) * (1.0 - smoothstep(0.925, 1.0, uv.y));
	float alpha = (volume * 0.89 + wet_lip * 0.17 + foam * 0.34 + wake) * reveal * edge;
	alpha *= 1.0 - smoothstep(0.08, 1.0, dissipation);
	COLOR = vec4(color, min(alpha, 0.92) * COLOR.a);
}
