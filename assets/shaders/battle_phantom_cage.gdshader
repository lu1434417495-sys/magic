shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float charge_progress : hint_range(0.0, 1.0) = 0.0;
uniform float flight_progress : hint_range(0.0, 1.0) = 0.0;
uniform float recovery_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec2 origin = vec2(0.0);
uniform vec2 endpoint = vec2(1.0, 0.0);
uniform vec2 source_ground = vec2(0.0);
uniform vec2 endpoint_ground = vec2(1.0, 0.0);
uniform vec2 direction = vec2(1.0, 0.0);
uniform float tile_width = 96.0;
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(1.0);
uniform float released = 0.0;
uniform float hit = 0.0;
uniform float critical = 0.0;
uniform float blocked = 0.0;
uniform float shielded = 0.0;
uniform sampler2D apparition_texture : source_color, filter_linear_mipmap, repeat_disable;
uniform vec2 apparition_texel = vec2(0.0008);

varying vec2 world_position;
varying vec2 carrier_uv;

void vertex() {
    world_position = VERTEX;
    carrier_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
}

float cage_hash(vec2 p) {
    p = fract(p * vec2(153.71, 263.47));
    p += dot(p, p.yx + 33.11 + seed * 0.019);
    return fract(p.x * p.y);
}

float cage_noise(vec2 p) {
    vec2 cell = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(cage_hash(cell), cage_hash(cell + vec2(1.0, 0.0)), f.x),
        mix(cage_hash(cell + vec2(0.0, 1.0)), cage_hash(cell + vec2(1.0)), f.x), f.y);
}

float cage_fbm(vec2 p) {
    float value = cage_noise(p) * 0.55;
    value += cage_noise(p * 2.05 + vec2(5.2, -3.7)) * 0.29;
    value += cage_noise(p * 4.17 + vec2(-6.8, 8.1)) * 0.16;
    return value;
}

vec2 rotate_point(vec2 p, float angle) {
    float c = cos(angle);
    float s = sin(angle);
    return vec2(c * p.x - s * p.y, s * p.x + c * p.y);
}

void fragment() {
    float w = max(tile_width, 1.0);
    float p = clamp(phase_progress, 0.0, 1.0);
    float fp = clamp(flight_progress, 0.0, 1.0);
    float charge_gate = 1.0 - step(0.5, phase);
    float flight_gate = step(0.5, phase) * (1.0 - step(1.5, phase));
    float impact_gate = step(1.5, phase) * (1.0 - step(2.5, phase));
    float miss_gate = step(2.5, phase) * (1.0 - step(3.5, phase));
    float fizzle_gate = step(3.5, phase);

    vec2 source_q = (world_position - origin) / w;
    float source_r = length(source_q);
    float source_angle = atan(source_q.y, source_q.x);
    float source_noise = cage_fbm(source_q * 8.3 + vec2(elapsed * 0.17, -elapsed * 0.19));
    float source_life = charge_gate * smoothstep(0.03, 0.27, charge_progress);
    float source_prism = (1.0 - smoothstep(0.014, 0.050,
        abs(source_r - mix(0.25, 0.095, charge_progress))))
        * (0.34 + 0.66 * abs(sin(source_angle * 3.0 + elapsed * 1.8))) * source_life;
    float source_fold = (1.0 - smoothstep(0.03, 0.22, source_r))
        * (0.18 + source_noise * 0.62)
        * (source_life + fizzle_gate * (1.0 - p));

    vec2 q = (world_position - endpoint) / w;
    float formed = flight_gate * smoothstep(0.02, 0.90, fp) + impact_gate + miss_gate;
    float fold = impact_gate * smoothstep(0.0, 0.24, p)
        * (1.0 - smoothstep(0.46, 0.92, p));
    float fade = impact_gate * smoothstep(0.50, 1.0, p)
        + miss_gate * smoothstep(0.12, 0.88, p);
    float side = q.x < 0.0 ? -1.0 : 1.0;
    vec2 swirled_q = rotate_point(q, -fade * (0.12 + length(q) * 0.11));
    float half_offset = side * ((1.0 - formed) * 0.24 - fold * 0.055 + fade * 0.28);
    vec2 art_p = swirled_q;
    art_p.x -= half_offset;
    art_p.x += side * sin(art_p.y * 7.0 + elapsed * 1.9 + side * seed * 0.01)
        * (0.012 + formed * 0.012 + fade * 0.025);
    art_p.y += sin(abs(art_p.x) * 8.0 - elapsed * 1.45) * 0.010 * formed;
    art_p.y -= (1.0 - formed) * 0.16;
    vec2 art_uv = (art_p - vec2(-0.92, -0.89)) / vec2(1.84, 1.78);
    float bounds = step(0.0, art_uv.x) * step(art_uv.x, 1.0)
        * step(0.0, art_uv.y) * step(art_uv.y, 1.0);
    vec4 art = texture(apparition_texture, art_uv);
    float neighbor_alpha = max(max(
        texture(apparition_texture, art_uv + vec2(apparition_texel.x * 2.0, 0.0)).a,
        texture(apparition_texture, art_uv - vec2(apparition_texel.x * 2.0, 0.0)).a),
        max(texture(apparition_texture, art_uv + vec2(0.0, apparition_texel.y * 2.0)).a,
        texture(apparition_texture, art_uv - vec2(0.0, apparition_texel.y * 2.0)).a));
    float reveal_line = 1.03 - formed * 1.16;
    float reveal = smoothstep(reveal_line - 0.045, reveal_line + 0.075,
        art_uv.y + cage_noise(art_uv * 17.0 + seed) * 0.030);
    float dissolve = smoothstep(fade * 1.30 - 0.22, fade * 1.30 + 0.11,
        cage_fbm(art_uv * 34.0 + vec2(elapsed * 0.16, -elapsed * 0.12)));
    float art_alpha = art.a * bounds * reveal * dissolve * formed * 0.86;
    float art_rim = max(0.0, neighbor_alpha - art.a * 0.76)
        * bounds * reveal * dissolve * formed * (1.0 - fade);
    float shimmer = pow(max(0.0, sin(art_uv.y * 17.0 + art_uv.x * 9.0
        - elapsed * 2.0 + seed * 0.01)), 10.0) * art.a * formed * (1.0 - fade);
    vec3 art_color = art.rgb * (0.97 + shimmer * 0.10 + fold * 0.04)
        + vec3(0.16, 0.32, 0.44) * art_rim * 0.34;
    art_color = mix(art_color, vec3(0.42, 0.78, 1.14),
        clamp((blocked + shielded) * 0.12, 0.0, 0.20));

    float prism_motes = 0.0;
    float mote_cores = 0.0;
    for (int mote = 0; mote < 18; mote++) {
        float fi = float(mote);
        float identity = cage_hash(vec2(fi + 3.8, seed * 0.015));
        float gather = clamp(formed * 1.10 - fract(identity + fi * 0.137) * 0.18, 0.0, 1.0);
        float radius = mix(0.90 + identity * 0.16, 0.42 + identity * 0.14, gather)
            + fade * (0.16 + identity * 0.30);
        float angle = fi * 2.39996 + seed * 0.010
            + gather * (1.8 + identity * 1.2) + fade * (2.2 + identity * 1.5);
        vec2 at = vec2(cos(angle), sin(angle) * 0.88) * radius;
        float mote_life = formed * (1.0 - fade) * smoothstep(0.02, 0.16, gather);
        prism_motes += exp(-length(q - at) * (58.0 + identity * 44.0)) * mote_life;
        mote_cores += exp(-length(q - at) * (122.0 + identity * 70.0)) * mote_life;
    }
    float q_r = length(q);
    float q_angle = atan(q.y, q.x);
    float lens_radius = 0.17 + 0.045 * cos(q_angle * 4.0 + elapsed * 1.2);
    float lens = (1.0 - smoothstep(lens_radius, lens_radius + 0.035, q_r))
        * impact_gate * sin(clamp(p / 0.31, 0.0, 1.0) * 3.14159265)
        * (0.72 + critical * 0.16);
    float ripple = (1.0 - smoothstep(0.018, 0.055,
        abs(q_r - (0.21 + p * 0.42 + 0.025 * cos(q_angle * 4.0)))))
        * impact_gate * (1.0 - smoothstep(0.30, 0.96, p));

    vec2 ground_q = (world_position - endpoint_ground) / w;
    float ground_noise = cage_fbm(ground_q * vec2(5.1, 8.6)
        + vec2(elapsed * 0.10, -elapsed * 0.08));
    float ground_life = flight_gate * smoothstep(0.10, 0.58, fp) * 0.28
        + impact_gate * (1.0 - p) * 0.58
        + miss_gate * (1.0 - p) * 0.22;
    float ground_refraction = (1.0 - smoothstep(0.07, 0.62 + ground_noise * 0.08,
        length(ground_q * vec2(0.80, 3.9))))
        * (0.28 + ground_noise * 0.72) * ground_life;

    vec3 neutral_tint = clamp(tint, vec3(0.76), vec3(1.14));
    vec3 ink = vec3(0.025, 0.018, 0.095) * neutral_tint;
    vec3 violet = vec3(0.36, 0.12, 0.67) * neutral_tint;
    vec3 cyan = vec3(0.26, 0.82, 1.28) * neutral_tint;
    vec3 pearl = vec3(1.20, 0.96, 1.42);
    float fx_alpha = source_prism * 0.46 + source_fold * 0.24
        + prism_motes * 0.42 + mote_cores * 0.68 + lens * 0.30
        + ripple * 0.36 + ground_refraction * 0.16
        + art_rim * 0.24 + shimmer * 0.16;
    vec3 fx_color = (ink * (source_fold + ground_refraction)
        + violet * (source_prism + prism_motes)
        + cyan * (art_rim + ripple)
        + pearl * (mote_cores + lens + shimmer))
        / max(source_fold + ground_refraction + source_prism + prism_motes
            + art_rim + ripple + mote_cores + lens + shimmer, 0.001);
    float alpha = art_alpha + fx_alpha * (1.0 - art_alpha);
    vec3 color = (art_color * art_alpha + fx_color * fx_alpha * (1.0 - art_alpha))
        / max(alpha, 0.001);
    float carrier_edge = smoothstep(0.0, 0.020, carrier_uv.x)
        * smoothstep(0.0, 0.020, carrier_uv.y)
        * smoothstep(0.0, 0.020, 1.0 - carrier_uv.x)
        * smoothstep(0.0, 0.020, 1.0 - carrier_uv.y);
    COLOR = vec4(color, min(alpha, 0.94) * carrier_edge * COLOR.a);
}
