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

float drain_hash(vec2 p) {
    p = fract(p * vec2(171.17, 287.43));
    p += dot(p, p.yx + 29.53 + seed * 0.017);
    return fract(p.x * p.y);
}

float drain_noise(vec2 p) {
    vec2 cell = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(drain_hash(cell), drain_hash(cell + vec2(1.0, 0.0)), f.x),
        mix(drain_hash(cell + vec2(0.0, 1.0)), drain_hash(cell + vec2(1.0)), f.x), f.y);
}

float drain_fbm(vec2 p) {
    float value = drain_noise(p) * 0.55;
    value += drain_noise(p * 2.03 + vec2(3.9, -6.1)) * 0.29;
    value += drain_noise(p * 4.11 + vec2(-8.4, 4.7)) * 0.16;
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
    float source_noise = drain_fbm(source_q * 8.0 + vec2(elapsed * 0.20, -elapsed * 0.16));
    float source_life = charge_gate * smoothstep(0.03, 0.27, charge_progress);
    float source_petal = (1.0 - smoothstep(0.016, 0.050,
        abs(source_r - (0.10 + 0.038 * cos(source_angle * 5.0 - elapsed * 1.6)))))
        * source_life;
    float source_spiral = (1.0 - smoothstep(0.016, 0.055,
        abs(sin(source_angle * 2.0 + source_r * 20.0 + elapsed * 1.8))))
        * (1.0 - smoothstep(0.06, 0.27, source_r)) * source_life * 0.66;
    float source_core = (1.0 - smoothstep(0.02, 0.085, source_r))
        * (0.26 + source_noise * 0.56)
        * (source_life + fizzle_gate * (1.0 - p));

    vec2 q = (world_position - endpoint) / w;
    float formed = flight_gate * smoothstep(0.02, 0.90, fp) + impact_gate + miss_gate;
    float inward = flight_gate * smoothstep(0.06, 0.96, fp)
        + impact_gate + miss_gate * 0.88;
    float pulse = impact_gate * sin(clamp(p / 0.28, 0.0, 1.0) * 3.14159265);
    float fade = impact_gate * smoothstep(0.62, 1.0, p)
        + miss_gate * smoothstep(0.22, 0.92, p);
    float rotation = (1.0 - formed) * 0.15
        + sin(elapsed * 1.45 + seed * 0.012) * 0.018 * formed
        + fade * 0.18;
    float art_scale = mix(1.16, 1.0, formed) - pulse * 0.035 - fade * 0.10;
    vec2 art_p = rotate_point(q, -rotation) / max(art_scale, 0.74);
    art_p.x += sin(art_p.y * 8.0 - elapsed * 2.1) * 0.014 * formed;
    art_p.y += cos(art_p.x * 7.0 + elapsed * 1.5) * 0.010 * formed;
    vec2 art_uv = (art_p - vec2(-0.92, -0.88)) / vec2(1.84, 1.72);
    float bounds = step(0.0, art_uv.x) * step(art_uv.x, 1.0)
        * step(0.0, art_uv.y) * step(art_uv.y, 1.0);
    vec4 art = texture(apparition_texture, art_uv);
    float neighbor_alpha = max(max(
        texture(apparition_texture, art_uv + vec2(apparition_texel.x * 2.0, 0.0)).a,
        texture(apparition_texture, art_uv - vec2(apparition_texel.x * 2.0, 0.0)).a),
        max(texture(apparition_texture, art_uv + vec2(0.0, apparition_texel.y * 2.0)).a,
        texture(apparition_texture, art_uv - vec2(0.0, apparition_texel.y * 2.0)).a));
    float reveal_radius = mix(0.04, 0.78, formed);
    vec2 reveal_q = (art_uv - vec2(0.50, 0.79)) * vec2(1.0, 0.92);
    float reveal = 1.0 - smoothstep(reveal_radius - 0.10, reveal_radius + 0.08,
        length(reveal_q) - drain_noise(art_uv * 18.0 + seed) * 0.04);
    float dissolve = smoothstep(fade * 1.30 - 0.22, fade * 1.30 + 0.10,
        drain_fbm(art_uv * 35.0 + vec2(elapsed * 0.14, -elapsed * 0.09)));
    float art_alpha = art.a * bounds * reveal * dissolve * formed * 0.92;
    float art_rim = max(0.0, neighbor_alpha - art.a * 0.76)
        * bounds * reveal * dissolve * formed * (1.0 - fade);
    vec3 art_color = art.rgb * (0.97 + pulse * 0.08)
        + vec3(0.30, 0.08, 0.11) * art_rim * 0.32;
    art_color = mix(art_color, vec3(0.42, 0.76, 1.12),
        clamp((blocked + shielded) * 0.12, 0.0, 0.20));

    float inward_motes = 0.0;
    float gold_sparks = 0.0;
    for (int mote = 0; mote < 22; mote++) {
        float fi = float(mote);
        float identity = drain_hash(vec2(fi + 4.6, seed * 0.013));
        float stagger = fract(identity + fi * 0.173);
        float travel = clamp(inward * 1.12 - stagger * 0.20 + impact_gate * p * 0.24, 0.0, 1.12);
        float radius = max(0.035, (0.78 + identity * 0.22) * (1.0 - travel * 0.82));
        float angle = fi * 2.39996 + seed * 0.011 + travel * (2.5 + identity * 1.8);
        vec2 at = vec2(cos(angle), sin(angle) * 0.88) * radius;
        float mote_life = formed * (1.0 - fade) * smoothstep(0.03, 0.18, travel);
        inward_motes += exp(-length(q - at) * (54.0 + identity * 42.0)) * mote_life;
        gold_sparks += exp(-length(q - at) * (118.0 + identity * 68.0)) * mote_life;
    }
    float heart_flash = (1.0 - smoothstep(0.018, 0.105, length(q - vec2(0.0, 0.53))))
        * pulse * (0.82 + critical * 0.18);
    float recoil_wave = (1.0 - smoothstep(0.018, 0.055,
        abs(length(q) - (0.15 + p * 0.42))))
        * impact_gate * (1.0 - smoothstep(0.26, 0.94, p));

    vec2 ground_q = (world_position - endpoint_ground) / w;
    float ground_noise = drain_fbm(ground_q * vec2(4.8, 8.6)
        + vec2(elapsed * 0.09, -elapsed * 0.13));
    float ground_life = flight_gate * smoothstep(0.12, 0.62, fp) * 0.30
        + impact_gate * (1.0 - p) * 0.66
        + miss_gate * (1.0 - p) * 0.24;
    float ground_pool = (1.0 - smoothstep(0.07, 0.58 + ground_noise * 0.08,
        length(ground_q * vec2(0.82, 3.7))))
        * (0.30 + ground_noise * 0.70) * ground_life;

    vec3 neutral_tint = clamp(tint, vec3(0.76), vec3(1.14));
    vec3 black_cherry = vec3(0.10, 0.008, 0.035) * neutral_tint;
    vec3 blood = vec3(0.92, 0.045, 0.20) * neutral_tint;
    vec3 magenta = vec3(0.88, 0.14, 0.72) * neutral_tint;
    vec3 warm_gold = vec3(1.38, 0.83, 0.32);
    float fx_alpha = source_petal * 0.52 + source_spiral * 0.46 + source_core * 0.28
        + inward_motes * 0.47 + gold_sparks * 0.74 + heart_flash * 0.62
        + recoil_wave * 0.34 + ground_pool * 0.18 + art_rim * 0.24;
    vec3 fx_color = (black_cherry * (source_core + ground_pool)
        + blood * (source_petal + recoil_wave)
        + magenta * (source_spiral + inward_motes + art_rim)
        + warm_gold * (gold_sparks + heart_flash))
        / max(source_core + ground_pool + source_petal + recoil_wave + source_spiral
            + inward_motes + art_rim + gold_sparks + heart_flash, 0.001);
    float alpha = art_alpha + fx_alpha * (1.0 - art_alpha);
    vec3 color = (art_color * art_alpha + fx_color * fx_alpha * (1.0 - art_alpha))
        / max(alpha, 0.001);
    float carrier_edge = smoothstep(0.0, 0.020, carrier_uv.x)
        * smoothstep(0.0, 0.020, carrier_uv.y)
        * smoothstep(0.0, 0.020, 1.0 - carrier_uv.x)
        * smoothstep(0.0, 0.020, 1.0 - carrier_uv.y);
    COLOR = vec4(color, min(alpha, 0.96) * carrier_edge * COLOR.a);
}
