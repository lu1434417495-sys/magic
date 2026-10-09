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
uniform vec3 tint : source_color = vec3(0.52, 0.10, 0.78);
varying vec2 word_uv;
varying vec2 world_position;

void vertex() {
    word_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    world_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash_apocalypse(vec2 p) {
    p = fract(p * vec2(127.17, 311.73));
    p += dot(p, p.yx + 31.91 + seed * 0.019);
    return fract(p.x * p.y);
}

float noise_apocalypse(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_apocalypse(i), hash_apocalypse(i + vec2(1.0, 0.0)), f.x),
        mix(hash_apocalypse(i + vec2(0.0, 1.0)), hash_apocalypse(i + vec2(1.0)), f.x), f.y);
}

float fbm_apocalypse(vec2 p) {
    float value = noise_apocalypse(p) * 0.53;
    p = p * 2.07 + vec2(5.2, 17.3);
    value += noise_apocalypse(p) * 0.29;
    p = p * 2.13 + vec2(21.7, 3.6);
    return value + noise_apocalypse(p) * 0.18;
}

float rune_stroke(vec2 p) {
    float spine = 1.0 - smoothstep(0.025, 0.095, abs(p.x + sin(p.y * 8.0) * 0.035));
    float crown = 1.0 - smoothstep(0.025, 0.085, abs(p.y + 0.37 + abs(p.x) * 0.38));
    float bar = (1.0 - smoothstep(0.018, 0.075, abs(p.y - 0.04)))
        * (1.0 - smoothstep(0.18, 0.52, abs(p.x)));
    float hooks = (1.0 - smoothstep(0.025, 0.075, abs(abs(p.x) - 0.27 - p.y * 0.18)))
        * (1.0 - smoothstep(-0.34, 0.30, p.y));
    return clamp(max(max(spine, crown), max(bar, hooks)), 0.0, 1.0);
}

float cell_visibility() {
    float omen = (formation * 0.10 + travel * 0.06) * (1.0 - step(0.001, contact));
    float ignition = smoothstep(0.00, 0.16, contact) * (1.0 - smoothstep(0.16, 0.42, contact));
    float reign = smoothstep(0.12, 0.32, contact) * (1.0 - smoothstep(0.52, 0.78, contact));
    float ash = smoothstep(0.56, 0.76, contact) * (1.0 - smoothstep(0.84, 1.0, contact));
    return clamp(omen + ignition + reign * 0.82 + ash * 0.42, 0.0, 1.0) * (1.0 - dissipation * 0.35);
}

vec4 apocalypse_cell() {
    vec2 p = (word_uv - vec2(0.5, 0.69)) * vec2(2.25, 2.55);
    vec2 world = world_position * vec2(0.72, 0.48);
    float ascent = elapsed * 0.72;
    float broad = fbm_apocalypse(p * vec2(1.45, 1.18) + world + vec2(0.0, ascent));
    float world_field = fbm_apocalypse(world_position * vec2(1.16, 0.83)
        + vec2(-elapsed * 0.19, elapsed * 0.34) + seed * 0.013);
    float world_stream = smoothstep(0.37, 0.70, world_field)
        * (0.72 + 0.28 * fbm_apocalypse(world_position * 2.7 - vec2(elapsed * 0.31, 0.0)));
    vec2 warp = vec2(fbm_apocalypse(p * 2.2 + world + vec2(3.7, ascent)),
        fbm_apocalypse(p * 2.0 - world + vec2(11.4, -ascent * 0.61))) - 0.5;
    vec2 q = p + warp * vec2(0.23, 0.12);
    float column_shape = 1.0 - smoothstep(0.30 + broad * 0.22, 0.82, abs(q.x) + max(q.y + 0.15, 0.0) * 0.19);
    column_shape *= 1.0 - smoothstep(0.98, 1.42, abs(q.y + 0.08));
    float smoke_density = smoothstep(0.30, 0.72, broad * 0.62
        + fbm_apocalypse(q * 4.1 + vec2(-ascent * 0.31, ascent * 1.43)) * 0.38) * column_shape;
    smoke_density = max(smoke_density, world_stream * 0.46
        * (1.0 - smoothstep(0.74, 1.34, abs(q.y))));
    float flame_fold = smoothstep(0.78, 0.96,
        fbm_apocalypse(q * vec2(5.2, 3.3) + vec2(1.7, ascent * 2.2))) * column_shape;
    vec2 floor_p = (word_uv - vec2(0.5, 0.845)) * vec2(2.0, 5.8);
    float floor_radius = length(floor_p);
    float ring = 1.0 - smoothstep(0.025, 0.090, abs(floor_radius - 0.56));
    float crack_angle = atan(floor_p.y, floor_p.x);
    float crack_ray = 1.0 - smoothstep(0.018, 0.085,
        abs(sin(crack_angle * 5.0 + seed) * floor_radius));
    float cracks = crack_ray * smoothstep(0.12, 0.34, floor_radius)
        * (1.0 - smoothstep(0.52, 0.93, floor_radius));
    vec2 rune_p = vec2(floor_p.x, floor_p.y * 0.72);
    float rune = rune_stroke(rune_p * 1.22) * (1.0 - smoothstep(0.54, 0.88, floor_radius)) * (0.18 + 0.82 * step(0.40, fract(seed * 0.731)));
    float ground_shadow = exp(-dot(floor_p * vec2(0.72, 1.15), floor_p * vec2(0.72, 1.15)) * 1.65);
    float side_light = clamp(0.30 + (-q.x * 0.34 - q.y * 0.16), 0.0, 1.0);
    float self_shadow = exp(-smoke_density * 1.65) * (0.44 + side_light * 0.75);
    vec3 black_violet = vec3(0.018, 0.003, 0.035);
    vec3 deep_purple = mix(vec3(0.28, 0.045, 0.50), tint * vec3(0.48, 0.31, 0.66), 0.42);
    vec3 ember_red = vec3(0.96, 0.10, 0.025);
    vec3 rune_gold = vec3(1.36, 0.66, 0.09);
    vec3 color = mix(black_violet, deep_purple, broad * 0.70 + self_shadow * 0.20) * (0.44 + side_light * 0.62);
    color += deep_purple * flame_fold * 2.25;
    float violet_lobe = smoothstep(0.43, 0.73, broad * 0.52 + world_field * 0.48)
        * smoke_density;
    color += vec3(0.46, 0.055, 0.82) * violet_lobe * (0.72 + side_light * 0.35);
    color += vec3(0.82, 0.10, 0.52) * world_stream * flame_fold * 0.44;
    color += mix(ember_red, rune_gold, rune) * (cracks * 0.56 + rune * 0.78)
        * (0.35 + contact * 0.88 + contact_flash);
    color += rune_gold * ground_shadow * contact_flash * 0.25;
    float alpha = smoke_density * 0.82 + flame_fold * 0.48
        + ring * 0.07 + cracks * 0.30 + rune * 0.25 + ground_shadow * contact_flash * 0.09;
    return vec4(color, min(alpha * cell_visibility(), 0.65));
}

vec4 apocalypse_mobile() {
    vec2 p = (word_uv - vec2(0.5)) * 2.0;
    vec2 direction = length(flow_bias) > 0.001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    float along = dot(p, direction);
    float across = dot(p, tangent);
    float mobile_mode = step(0.5, effect_mode) - step(1.5, effect_mode);
    float caster_mode = step(1.5, effect_mode) - step(2.5, effect_mode);
    float barrier_mode = step(2.5, effect_mode);
    float turbulence = fbm_apocalypse(p * 3.1 + vec2(elapsed * 0.55, -elapsed * 0.81));
    float projectile_body = 1.0 - smoothstep(0.42 + turbulence * 0.10, 0.82,
        length(vec2(along * 0.72, across * 1.16)));
    float projectile_tail = smoothstep(-0.96, -0.10, along) * (1.0 - smoothstep(-0.16, 0.44, along))
        * (1.0 - smoothstep(0.12, 0.64, abs(across) + turbulence * 0.12));
    float caster_column = (1.0 - smoothstep(0.24, 0.74, abs(p.x) + max(-p.y, 0.0) * 0.15))
        * (1.0 - smoothstep(0.72, 1.05, abs(p.y)));
    float barrier_curtain = (1.0 - smoothstep(0.58, 0.94, abs(p.x)))
        * (1.0 - smoothstep(0.72, 1.02, abs(p.y + sin(p.x * 5.0 + elapsed) * 0.08)));
    float body = (projectile_body + projectile_tail * 0.58) * mobile_mode
        + caster_column * caster_mode + barrier_curtain * barrier_mode;
    float eroded = smoothstep(0.31, 0.71, turbulence + body * 0.31) * body;
    float glyph = rune_stroke(p * vec2(1.08, 0.93)) * body;
    float hot = smoothstep(0.76, 0.95, fbm_apocalypse(p * 6.4 - vec2(elapsed * 1.4, elapsed * 0.6))) * eroded;
    float directional_light = clamp(0.34 - p.x * 0.31 - p.y * 0.22, 0.06, 1.0);
    vec3 color = mix(vec3(0.012, 0.002, 0.028), vec3(0.24, 0.025, 0.42),
        turbulence * 0.72 + directional_light * 0.20);
    color *= 0.44 + directional_light * 0.78;
    color += mix(vec3(0.92, 0.055, 0.03), vec3(1.38, 0.69, 0.11), glyph)
        * (hot * 0.55 + glyph * 1.15 + contact_flash * eroded * 0.24);
    float formed = smoothstep(0.0, 0.22, formation + travel);
    float alpha = (eroded * 0.86 + glyph * 0.64 + projectile_tail * mobile_mode * 0.25)
        * formed * (1.0 - dissipation);
    return vec4(color, alpha);
}

void fragment() {
    vec4 result = effect_mode < 0.5 ? apocalypse_cell() : apocalypse_mobile();
    if (effect_mode < 0.5) {
        // Erode the complete density layer too; world-space cloud additions
        // must not expose the rectangular drawing carrier.
        float contour_a = fbm_apocalypse(world_position * 2.1 + vec2(elapsed * 0.17, -elapsed * 0.23));
        float contour_b = fbm_apocalypse(world_position * 2.7 + vec2(6.8, 2.3) - elapsed * 0.13);
        vec2 volume_p = (word_uv - vec2(0.5, 0.59)) * vec2(2.18, 2.10);
        volume_p += (vec2(contour_a, contour_b) - vec2(0.5)) * 0.25;
        float volume_mask = 1.0 - smoothstep(0.52 + contour_b * 0.14, 1.00, length(volume_p));
        vec2 ground_p = (word_uv - vec2(0.5, 0.845)) * vec2(2.16, 6.20);
        float ground_mask = 1.0 - smoothstep(0.61 + contour_a * 0.10, 1.02, length(ground_p));
        result.a *= max(volume_mask, ground_mask);
    }
    float edge_width = effect_mode < 0.5 ? 0.16 : 0.045;
    vec2 edge = smoothstep(vec2(0.0), vec2(edge_width), word_uv)
        * smoothstep(vec2(0.0), vec2(edge_width), vec2(1.0) - word_uv);
    COLOR = vec4(result.rgb, result.a * edge.x * edge.y * COLOR.a);
}
