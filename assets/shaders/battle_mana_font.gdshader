shader_type canvas_item;
render_mode unshaded;

uniform float effect_mode = 0.0;
uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float travel : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float contact_flash : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec2 map_origin = vec2(0.0);
uniform vec2 flow_bias = vec2(1.0, 0.0);
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(0.12, 0.67, 0.72);
varying vec2 font_uv;
varying vec2 world_position;

void vertex() {
    font_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_font(vec2 p) {
    p = fract(p * vec2(197.31, 283.73));
    p += dot(p, p.yx + 25.17 + seed * 0.023);
    return fract(p.x * p.y);
}

float noise_font(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_font(i), hash_font(i + vec2(1.0, 0.0)), f.x),
        mix(hash_font(i + vec2(0.0, 1.0)), hash_font(i + vec2(1.0)), f.x), f.y);
}

float fbm_font(vec2 p) {
    float value = noise_font(p) * 0.56;
    p = p * 2.09 + vec2(11.7, 3.4);
    value += noise_font(p) * 0.28;
    p = p * 2.17 + vec2(4.1, 17.3);
    return value + noise_font(p) * 0.16;
}

float rising_ribbon(vec2 p, float phase, float width) {
    float center = sin(p.y * 4.7 + elapsed * 1.34 + phase) * 0.20
        + sin(p.y * 9.1 - elapsed * 0.71 + phase * 1.63) * 0.055;
    float filament = 1.0 - smoothstep(width, width + 0.060, abs(p.x - center));
    float taper = 1.0 - smoothstep(0.34, 0.97, abs(p.y));
    float broken = smoothstep(0.25, 0.62,
        noise_font(vec2(p.y * 4.2 - elapsed * 0.83, phase + floor(p.x * 3.0))));
    return filament * taper * (0.44 + broken * 0.56);
}

float calligraphy_arc(vec2 p, float radius, float phase) {
    float angle = atan(p.y, p.x);
    float arc = 1.0 - smoothstep(0.018, 0.060, abs(length(p) - radius));
    float gaps = smoothstep(0.13, 0.52,
        noise_font(vec2(floor((angle + phase) * 4.8), radius * 13.0 + seed)));
    return arc * gaps;
}

float font_envelope() {
    float lift = smoothstep(0.0, 0.14, contact);
    float release = 1.0 - smoothstep(0.67, 1.0, contact);
    return lift * release * (1.0 - dissipation * 0.40);
}

vec4 font_cell() {
    vec2 p = (font_uv - vec2(0.5, 0.60)) * vec2(2.18, 2.20);
    float rise = contact * 0.54;
    vec2 world_flow = world_position * vec2(0.62, 0.84);
    vec2 q = p;
    q.x += (fbm_font(p * 1.7 + world_flow + elapsed * 0.13) - 0.5) * 0.15;
    q.y += rise * 0.20;
    float ribbon_a = rising_ribbon(q + vec2(0.19, rise * 0.34), 1.1, 0.035);
    float ribbon_b = rising_ribbon(q - vec2(0.21, -rise * 0.21), 4.2, 0.028);
    float ribbon_c = rising_ribbon(q * vec2(1.08, 0.93), 7.6, 0.022) * 0.74;
    float ribbons = ribbon_a + ribbon_b + ribbon_c;

    vec2 seal_p = (font_uv - vec2(0.5, 0.825)) * vec2(2.22, 6.25);
    float seal = calligraphy_arc(seal_p, mix(0.24, 0.60, contact), 0.7)
        + calligraphy_arc(seal_p, mix(0.42, 0.74, contact), 2.9) * 0.62;
    float radial_strokes = 1.0 - smoothstep(0.018, 0.058,
        abs(sin(atan(seal_p.y, seal_p.x) * 5.0 + elapsed * 0.82)
            * length(seal_p)));
    radial_strokes *= smoothstep(0.20, 0.42, length(seal_p))
        * (1.0 - smoothstep(0.58, 0.91, length(seal_p))) * 0.46;
    seal += radial_strokes;

    float soft_light = 1.0 - smoothstep(0.18, 0.93,
        length(q * vec2(0.78, 1.05)));
    soft_light *= 0.58 + fbm_font(q * 2.3 - world_flow * 0.32) * 0.42;
    float knots = 1.0 - smoothstep(0.018, 0.069,
        length(fract((q + vec2(0.0, elapsed * 0.28)) * vec2(5.0, 6.5)) - 0.5));
    knots *= smoothstep(0.69, 0.90,
        hash_font(floor((q + vec2(0.0, elapsed * 0.28)) * vec2(5.0, 6.5))));
    knots *= soft_light;

    float self_shadow = exp(-(soft_light * 1.18 + ribbons * 0.83));
    float light = clamp(0.35 - q.x * 0.33 - q.y * 0.27, 0.0, 1.0);
    vec3 deep_blue = vec3(0.025, 0.13, 0.28);
    vec3 jade = mix(vec3(0.05, 0.62, 0.58), tint, 0.48);
    vec3 azure = vec3(0.19, 0.73, 1.05);
    vec3 pearl = vec3(0.76, 1.00, 0.95);
    vec3 color = mix(deep_blue, jade, soft_light * 0.66);
    color *= 0.45 + self_shadow * 0.36 + light * 0.42;
    color += mix(jade, azure, q.y * 0.5 + 0.5) * ribbons * 0.83;
    color += pearl * (seal * (0.48 + contact_flash * 0.34) + knots * 0.62);
    color += azure * soft_light * 0.17;
    float alpha = soft_light * 0.25 + ribbons * 0.61 + seal * 0.43 + knots * 0.49;
    return vec4(color, min(alpha * font_envelope(), 0.60));
}

vec4 font_mobile() {
    vec2 p = (font_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent_axis = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent_axis);
    float projectile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float knot = 1.0 - smoothstep(0.40, 0.88,
        length(vec2(along * 0.74, across * 1.18)));
    float tail = smoothstep(-1.02, -0.20, along)
        * (1.0 - smoothstep(-0.14, 0.31, along))
        * (1.0 - smoothstep(0.11, 0.55, abs(across)));
    float caster_wisp = 1.0 - smoothstep(0.43, 0.91,
        length(p * vec2(0.83, 1.12)));
    float barrier_script = (1.0 - smoothstep(0.62, 0.96, abs(p.x)))
        * (1.0 - smoothstep(0.57, 1.02, abs(p.y)))
        * (0.66 + noise_font(p * 4.0 + elapsed * 0.23) * 0.34);
    float silhouette = (knot + tail * 0.43) * projectile_mode
        + caster_wisp * caster_mode + barrier_script * barrier_mode;
    float ribbon = (rising_ribbon(p, 1.7, 0.038)
        + rising_ribbon(p.yx, 5.4, 0.028) * 0.63) * silhouette;
    float aura = smoothstep(0.28, 0.72,
        fbm_font(p * 2.3 + world_position * 0.20 - vec2(0.0, elapsed * 0.18)))
        * silhouette;
    float light = clamp(0.34 - p.x * 0.31 - p.y * 0.28, 0.0, 1.0)
        * exp(-aura * 1.21);
    vec3 color = mix(vec3(0.025, 0.13, 0.28), mix(vec3(0.05, 0.62, 0.58), tint, 0.48), aura);
    color *= 0.44 + light * 0.71;
    color += vec3(0.19, 0.73, 1.05) * ribbon * 0.82;
    color += vec3(0.76, 1.00, 0.95) * ribbon * contact_flash * 0.23;
    float fade = smoothstep(0.0, 0.22, formation + travel) * (1.0 - dissipation);
    float alpha = aura * 0.40 + ribbon * 0.61 + tail * projectile_mode * 0.12;
    return vec4(color, alpha * fade);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? font_cell() : font_mobile();
    if (effect_mode < 0.5) {
        float contour = fbm_font(world_position * 2.15
            + vec2(elapsed * 0.10, -elapsed * 0.14) + seed * 0.011);
        vec2 volume_p = (font_uv - vec2(0.5, 0.60)) * vec2(2.18, 2.20);
        float volume_mask = 1.0 - smoothstep(0.51 + contour * 0.10, 1.02,
            length(volume_p * vec2(0.80, 1.02)));
        vec2 ground_p = (font_uv - vec2(0.5, 0.825)) * vec2(2.22, 6.25);
        float ground_mask = 1.0 - smoothstep(0.62, 1.02, length(ground_p));
        result.a *= max(volume_mask, ground_mask);
    }
    float edge_width = effect_mode < 0.5 ? 0.15 : 0.052;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), font_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - font_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
