shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float flight_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec2 origin = vec2(0.0);
uniform vec2 endpoint = vec2(1.0, 0.0);
uniform vec2 endpoint_ground = vec2(1.0, 0.0);
uniform vec2 direction = vec2(1.0, 0.0);
uniform float tile_width = 96.0;
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(1.0);
uniform sampler2D apparition_texture : source_color, filter_linear_mipmap, repeat_disable;
uniform float released = 1.0;
uniform float hit = 0.0;
uniform float critical = 0.0;
uniform float blocked = 0.0;
uniform float shielded = 0.0;

varying vec2 world_position;
varying vec2 carrier_uv;

void vertex() {
    world_position = VERTEX;
    carrier_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
}

float soul_hash(vec2 p) {
    p = fract(p * vec2(147.13, 289.41));
    p += dot(p, p.yx + 35.73 + seed * 0.017);
    return fract(p.x * p.y);
}

float soul_noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(soul_hash(i), soul_hash(i + vec2(1.0, 0.0)), f.x),
        mix(soul_hash(i + vec2(0.0, 1.0)), soul_hash(i + vec2(1.0)), f.x), f.y);
}

float soft_line(float distance_value, float width) {
    return 1.0 - smoothstep(width * 0.34, width, distance_value);
}

float ellipse_rim(vec2 p, vec2 scale, float radius, float width) {
    return soft_line(abs(length(p * scale) - radius), width);
}

float curved_thread(float x, float y, float offset, float phase_offset,
        float tighten, float reveal) {
    float taper = mix(1.0, 0.72, tighten);
    float curve = offset * taper
        + sin(y * 5.8 + phase_offset + seed * 0.009) * (0.040 - tighten * 0.021)
        + sin(y * 12.0 + phase_offset * 1.7 - elapsed * 0.55) * 0.014;
    float width = mix(0.064, 0.035, clamp(y / 1.60, 0.0, 1.0));
    float thread = soft_line(abs(x - curve), width);
    float pulse = 0.58 + 0.42 * pow(max(0.0,
        sin(y * 10.0 - elapsed * 2.0 + phase_offset)), 4.0);
    return thread * pulse * reveal;
}

void fragment() {
    float w = max(tile_width, 1.0);
    float p = clamp(phase_progress, 0.0, 1.0);
    float charge_gate = 1.0 - step(0.5, phase);
    float flight_gate = step(0.5, phase) * (1.0 - step(1.5, phase));
    float impact_gate = step(1.5, phase) * (1.0 - step(2.5, phase));
    float miss_gate = step(2.5, phase) * (1.0 - step(3.5, phase));
    float fizzle_gate = step(3.5, phase);

    vec2 source_q = (world_position - origin) / w;
    float source_r = length(source_q);
    float source_a = atan(source_q.y, source_q.x);
    float source_wisp = soft_line(abs(source_r
        - (0.16 + 0.045 * sin(source_a * 4.0 - elapsed * 1.7))), 0.052);
    source_wisp *= charge_gate * smoothstep(0.04, 0.76, p);
    float source_flame = exp(-length(source_q * vec2(1.0, 0.70)
        - vec2(0.02 * sin(elapsed * 3.0), -0.035)) * 22.0)
        * charge_gate * smoothstep(0.22, 0.86, p);
    float fizzle_noise = soul_noise(source_q * 8.0 + vec2(elapsed * 0.24, -elapsed * 0.33));
    float fizzle = (1.0 - smoothstep(0.05, 0.36 + p * 0.12, source_r))
        * (0.18 + fizzle_noise * 0.82) * fizzle_gate * (1.0 - p);

    vec2 rise_vector = endpoint - endpoint_ground;
    float body_height = max(length(rise_vector), w * 0.54);
    vec2 rise_axis = length(rise_vector) > w * 0.08 ? normalize(rise_vector) : vec2(0.0, -1.0);
    vec2 cross_axis = vec2(-rise_axis.y, rise_axis.x);
    vec2 delta = world_position - endpoint_ground;
    float x = dot(delta, cross_axis) / w;
    float y = dot(delta, rise_axis) / body_height;
    vec2 q = vec2(x, y);
    float local_noise = soul_noise(vec2(x * 10.0 + seed * 0.009, y * 7.0 - elapsed * 0.27));

    float rise = flight_gate * smoothstep(0.0, 0.94, flight_progress)
        + impact_gate + miss_gate;
    float height_reveal = smoothstep(-0.07, 0.04, y)
        * (1.0 - smoothstep(rise * 1.82 - 0.10, rise * 1.82 + 0.08, y));
    float fade = flight_gate + impact_gate * (1.0 - smoothstep(0.66, 1.0, p))
        + miss_gate * (1.0 - p);
    float tighten = impact_gate * smoothstep(0.0, 0.30, p);
    float slump = miss_gate * smoothstep(0.08, 0.42, p);

    // The painted open lantern supplies the crown and curved metal silhouette.
    // It rises from the committed ground point, tightens at contact, then sheds
    // irregular pieces while the procedural soul currents keep flowing.
    float art_formed = clamp(flight_gate * flight_progress + impact_gate + miss_gate, 0.0, 1.0);
    float art_x = x / mix(0.90, 1.0, smoothstep(0.0, 0.82, art_formed));
    art_x /= mix(1.0, 0.91, tighten);
    float art_y = y + slump * smoothstep(0.30, 2.20, y) * 0.24;
    vec2 art_uv = vec2((art_x + 0.76) / 1.52, (2.25 - art_y) / 2.40);
    float flame_flow = sin(art_uv.y * 18.0 - elapsed * 2.4 + seed * 0.012)
        * (0.006 + 0.009 * smoothstep(0.0, 0.42, art_uv.y));
    art_uv.x += flame_flow * (0.45 + 0.55 * art_formed);
    vec2 art_cell = floor(art_uv * vec2(9.0, 13.0));
    float art_cell_hash = soul_hash(art_cell + vec2(seed * 0.01, 17.0));
    float shed = impact_gate * smoothstep(0.50, 1.0, p);
    art_uv += vec2(art_cell_hash - 0.5, 0.18 + art_cell_hash * 0.24)
        * shed * shed * 0.16;
    float art_noise = soul_noise(art_uv * 27.0 + vec2(elapsed * 0.10, seed * 0.009));
    float rise_line = 1.04 - art_formed * 1.20;
    float art_reveal = smoothstep(rise_line - 0.055, rise_line + 0.045,
        art_uv.y + art_noise * 0.045);
    float art_dissolve = smoothstep(shed * 1.28 - 0.23,
        shed * 1.28 + 0.15, art_noise);
    vec4 apparition = texture(apparition_texture, art_uv);
    float art_bounds = step(0.0, art_uv.x) * step(art_uv.x, 1.0)
        * step(0.0, art_uv.y) * step(art_uv.y, 1.0);
    float art_alpha = apparition.a * art_bounds * art_reveal * art_dissolve
        * fade * released * 0.90;
    vec3 art_color = apparition.rgb
        + vec3(0.03, 0.15, 0.16) * (0.5 + 0.5 * sin(elapsed * 2.0 + art_uv.y * 16.0))
            * art_alpha
        + vec3(0.20, 0.10, 0.34) * shed * (1.0 - art_noise);

    float normalized_y = clamp(y / 1.48, 0.0, 1.0);
    float lantern_width = (0.50 + 0.12 * sin(normalized_y * 3.14159265))
        * mix(1.0, 0.82, tighten);
    lantern_width *= 1.0 - slump * smoothstep(0.18, 1.40, y) * 0.45;
    float side_distance = abs(abs(x) - lantern_width);
    float outer_rib = soft_line(side_distance, 0.076) * height_reveal * fade;
    float outer_highlight = soft_line(abs(abs(x) - (lantern_width - 0.018)), 0.024)
        * height_reveal * fade;

    float inner_a = curved_thread(x, y, -0.26, 0.8, tighten, height_reveal);
    float inner_b = curved_thread(x, y, -0.07, 2.2, tighten, height_reveal);
    float inner_c = curved_thread(x, y, 0.12, 4.0, tighten, height_reveal);
    float inner_d = curved_thread(x, y, 0.30, 5.7, tighten, height_reveal);
    float soul_threads = (inner_a * 0.72 + inner_b + inner_c + inner_d * 0.72) * fade;

    float shell_inside = (1.0 - smoothstep(lantern_width - 0.02,
        lantern_width + 0.04, abs(x))) * height_reveal * fade;
    float shell_haze = shell_inside * (0.22 + local_noise * 0.28)
        * smoothstep(0.02, 0.24, y) * (1.0 - smoothstep(1.32, 1.52, y));
    float current_band = shell_inside * pow(max(0.0,
        sin(y * 13.0 + x * 4.0 - elapsed * 2.4)), 10.0) * 0.65;

    float base_rim = ellipse_rim(vec2(x, y - 0.03), vec2(1.0, 3.7), 0.49, 0.060)
        * rise * fade;
    float shoulder_rim = ellipse_rim(vec2(x, y - 1.43), vec2(1.0, 3.8), 0.49, 0.060)
        * smoothstep(0.64, 0.96, rise) * fade;
    float cap_rim = ellipse_rim(vec2(x, y - 1.54), vec2(1.0, 3.2), 0.34, 0.055)
        * smoothstep(0.74, 1.0, rise) * fade;

    vec2 flame_q = vec2(x, (y - 1.58) * 0.92);
    float flame_y = clamp(flame_q.y / 0.54, 0.0, 1.0);
    float flame_center = sin(y * 7.0 - elapsed * 2.1 + seed * 0.013)
        * (0.055 + flame_y * 0.035);
    float flame_width = mix(0.25, 0.015, pow(flame_y, 0.72));
    float flame_body = (1.0 - smoothstep(flame_width * 0.70, flame_width,
        abs(x - flame_center)))
        * smoothstep(-0.06, 0.05, flame_q.y)
        * (1.0 - smoothstep(0.47, 0.56, flame_q.y));
    float flame_hollow = (1.0 - smoothstep(flame_width * 0.18, flame_width * 0.46,
        abs(x - flame_center + 0.018)))
        * smoothstep(0.02, 0.18, flame_q.y) * (1.0 - smoothstep(0.32, 0.48, flame_q.y));
    float soul_flame = max(flame_body - flame_hollow * 0.48, 0.0)
        * smoothstep(0.78, 1.0, rise) * fade;

    vec2 jewel_q = vec2(x, (y - 1.42) * 1.9);
    float jewel = ellipse_rim(jewel_q, vec2(1.0), 0.105, 0.035);
    float jewel_core = exp(-length(jewel_q) * 24.0);
    float lock_flash = (jewel + jewel_core * 0.80)
        * impact_gate * sin(clamp(p / 0.32, 0.0, 1.0) * 3.14159265);

    float spirit = 0.0;
    float spirit_tail = soft_line(abs(x - 0.12 * sin(y * 5.0 - elapsed * 1.3)),
        0.10 + y * 0.015);
    spirit += spirit_tail * smoothstep(0.20, 0.55, y) * (1.0 - smoothstep(1.03, 1.32, y));
    spirit += exp(-length(vec2(x, (y - 1.05) * 1.4)) * 8.0) * 0.68;
    spirit *= shell_inside * fade * (0.40 + local_noise * 0.32);

    float motes = 0.0;
    for (int mote = 0; mote < 16; mote++) {
        float i = float(mote);
        float identity = soul_hash(vec2(i + 2.7, seed * 0.01));
        float side = mod(i, 2.0) < 1.0 ? -1.0 : 1.0;
        float upward = fract(identity + p * (0.62 + identity * 0.54));
        vec2 at = vec2(side * (0.31 + identity * 0.48)
                + sin(i * 2.4 + elapsed * 1.8) * 0.045,
            0.16 + upward * 1.65);
        float glow = exp(-length(q - at) * (54.0 + identity * 38.0));
        float mote_gate = flight_gate * smoothstep(0.18, 0.64, flight_progress)
            + impact_gate * smoothstep(0.04, 0.28, p) * (1.0 - smoothstep(0.72, 1.0, p));
        motes += glow * mote_gate;
    }
    motes *= released;

    float leak = 0.0;
    if (impact_gate > 0.5) {
        for (int shard = 0; shard < 11; shard++) {
            float i = float(shard);
            float identity = soul_hash(vec2(i + 9.3, seed * 0.013));
            float side = mod(i, 2.0) < 1.0 ? -1.0 : 1.0;
            vec2 at = vec2(side * (0.24 + identity * 0.28 + p * (0.16 + identity * 0.18)),
                0.32 + mod(i, 5.0) * 0.25 + p * (0.16 + identity * 0.34));
            float leak_fade = smoothstep(0.10, 0.30, p) * (1.0 - smoothstep(0.64, 1.0, p));
            leak += exp(-length(q - at) * (58.0 + identity * 40.0)) * leak_fade;
        }
        leak *= hit * (1.0 - blocked);
    }

    vec2 ground_q = (world_position - endpoint_ground) / w * vec2(1.0, 3.7);
    float ground_pool = (1.0 - smoothstep(0.07, 0.56 + local_noise * 0.06, length(ground_q)))
        * (flight_gate + impact_gate * (1.0 - p) + miss_gate * (1.0 - p));
    float ground_rim = soft_line(abs(length(ground_q) - (0.37 + tighten * 0.14)), 0.070)
        * impact_gate * (1.0 - smoothstep(0.62, 1.0, p));

    outer_rib *= 1.0 - slump * smoothstep(0.18, 1.52, y);
    outer_highlight *= 1.0 - slump;
    soul_threads *= 1.0 - slump * smoothstep(0.10, 1.50, y);
    soul_flame *= 1.0 - slump;

    vec3 neutral_tint = clamp(tint, vec3(0.72), vec3(1.16));
    vec3 abyss = vec3(0.010, 0.050, 0.080) * neutral_tint;
    vec3 deep_teal = vec3(0.025, 0.32, 0.34) * neutral_tint;
    vec3 ghost_teal = vec3(0.08, 0.86, 0.76) * neutral_tint;
    vec3 ghost_cyan = vec3(0.42, 1.30, 1.12);
    vec3 pearl = vec3(0.82, 1.36, 1.20);
    vec3 violet_core = vec3(0.32, 0.18, 0.66);
    vec3 shield_blue = vec3(0.36, 0.73, 1.18);
    float dark_weight = fizzle + ground_pool * 0.52 + shell_haze * 0.28
        + outer_rib * 0.10 + source_wisp * 0.48;
    float teal_weight = outer_rib * 0.16 + soul_threads * 0.24 + shoulder_rim * 0.14
        + base_rim * 0.16 + cap_rim * 0.14 + current_band * 0.36 + source_flame * 0.42;
    float light_weight = outer_highlight * 0.66 + soul_flame * 0.82
        + lock_flash * (0.90 + critical * 0.18) + motes * 0.68 + leak * 0.72
        + ground_rim * 0.48 + source_flame * 0.58;
    float spirit_weight = spirit * 0.38 + jewel * 0.45 + jewel_core * lock_flash * 0.50;
    vec3 light_color = mix(pearl, shield_blue,
        clamp(blocked + shielded, 0.0, 1.0) * 0.52);
    vec3 color = (mix(abyss, deep_teal, 0.46) * dark_weight
        + ghost_teal * teal_weight + light_color * light_weight
        + mix(violet_core, ghost_cyan, 0.46) * spirit_weight)
        / max(dark_weight + teal_weight + light_weight + spirit_weight, 0.001);
    float alpha = fizzle * 0.34 + ground_pool * 0.18 + shell_haze * 0.055
        + outer_rib * 0.13 + outer_highlight * 0.10 + soul_threads * 0.20
        + base_rim * 0.15 + shoulder_rim * 0.14 + cap_rim * 0.14
        + current_band * 0.12 + soul_flame * 0.38 + lock_flash * 0.44
        + spirit * 0.18 + jewel * 0.40 + motes * 0.74 + leak * 0.76
        + ground_rim * 0.46 + source_wisp * 0.42 + source_flame * 0.58;
    vec2 edge = smoothstep(vec2(0.0), vec2(0.038), carrier_uv)
        * smoothstep(vec2(0.0), vec2(0.038), vec2(1.0) - carrier_uv);
    float fx_alpha = min(alpha, 0.80);
    float combined_alpha = art_alpha + fx_alpha * (1.0 - art_alpha);
    vec3 combined_color = (art_color * art_alpha
        + color * fx_alpha * (1.0 - art_alpha)) / max(combined_alpha, 0.001);
    COLOR = vec4(combined_color, min(combined_alpha, 0.94) * edge.x * edge.y * COLOR.a);
}
