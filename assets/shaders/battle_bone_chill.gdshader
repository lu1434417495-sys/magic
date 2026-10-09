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

float bone_hash(vec2 p) {
    p = fract(p * vec2(127.31, 311.73));
    p += dot(p, p.yx + 31.17 + seed * 0.013);
    return fract(p.x * p.y);
}

float bone_noise(vec2 p) {
    vec2 cell = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(bone_hash(cell), bone_hash(cell + vec2(1.0, 0.0)), f.x),
        mix(bone_hash(cell + vec2(0.0, 1.0)), bone_hash(cell + vec2(1.0)), f.x), f.y);
}

float bone_fbm(vec2 p) {
    float value = bone_noise(p) * 0.57;
    value += bone_noise(p * 2.07 + vec2(4.7, -2.9)) * 0.28;
    value += bone_noise(p * 4.19 + vec2(-7.3, 5.1)) * 0.15;
    return value;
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
    float source_noise = bone_fbm(source_q * 7.4 + vec2(elapsed * 0.18, -elapsed * 0.25));
    float source_life = charge_gate * smoothstep(0.03, 0.28, charge_progress);
    float source_crown = (1.0 - smoothstep(0.014, 0.050,
        abs(source_r - mix(0.25, 0.09, charge_progress))))
        * (0.34 + 0.66 * pow(abs(sin(source_angle * 4.0 - elapsed * 1.7)), 2.0))
        * source_life;
    float source_mist = (1.0 - smoothstep(0.035, 0.25, source_r))
        * (0.18 + source_noise * 0.56)
        * (source_life + fizzle_gate * (1.0 - p));

    vec2 q = (world_position - endpoint) / w;
    float formed = flight_gate * smoothstep(0.02, 0.88, fp) + impact_gate + miss_gate;
    float clutch = impact_gate * smoothstep(0.0, 0.24, p)
        * (1.0 - smoothstep(0.52, 0.96, p));
    float fade = impact_gate * smoothstep(0.58, 1.0, p)
        + miss_gate * smoothstep(0.18, 0.92, p);
    float side = q.x < 0.0 ? -1.0 : 1.0;
    float half_offset = side * ((1.0 - formed) * 0.25 - clutch * 0.085 + fade * 0.25);
    vec2 art_p = q;
    art_p.x -= half_offset;
    art_p.x += side * clutch * (art_p.y + 0.12) * 0.055;
    art_p.y -= (1.0 - formed) * 0.18;
    art_p.y += fade * (0.035 + abs(q.x) * 0.045);
    vec2 art_uv = (art_p - vec2(-0.94, -0.92)) / vec2(1.88, 1.82);
    float bounds = step(0.0, art_uv.x) * step(art_uv.x, 1.0)
        * step(0.0, art_uv.y) * step(art_uv.y, 1.0);
    vec4 art = texture(apparition_texture, art_uv);
    float neighbor_alpha = max(max(
        texture(apparition_texture, art_uv + vec2(apparition_texel.x * 2.2, 0.0)).a,
        texture(apparition_texture, art_uv - vec2(apparition_texel.x * 2.2, 0.0)).a),
        max(texture(apparition_texture, art_uv + vec2(0.0, apparition_texel.y * 2.2)).a,
        texture(apparition_texture, art_uv - vec2(0.0, apparition_texel.y * 2.2)).a));
    float reveal_line = 1.04 - formed * 1.15;
    float reveal = smoothstep(reveal_line - 0.035, reveal_line + 0.070,
        art_uv.y + bone_noise(art_uv * 18.0 + seed) * 0.025);
    float dissolve = smoothstep(fade * 1.30 - 0.24, fade * 1.30 + 0.09,
        bone_fbm(art_uv * 34.0 + vec2(elapsed * 0.10, -elapsed * 0.16)));
    float art_alpha = art.a * bounds * reveal * dissolve * formed * 0.94;
    float art_rim = max(0.0, neighbor_alpha - art.a * 0.72)
        * bounds * reveal * dissolve * formed * (1.0 - fade);
    vec3 art_color = art.rgb * (0.96 + clutch * 0.08)
        + vec3(0.10, 0.24, 0.34) * art_rim * (0.42 + critical * 0.14);
    art_color = mix(art_color, vec3(0.46, 0.78, 1.14),
        clamp((shielded + blocked) * 0.13, 0.0, 0.22));

    vec2 ground_q = (world_position - endpoint_ground) / w;
    float mist_noise = bone_fbm(ground_q * vec2(4.8, 8.7)
        + vec2(elapsed * 0.17, -elapsed * 0.23));
    vec2 mist_q = ground_q;
    mist_q.x += sin(ground_q.y * 8.0 + elapsed * 0.9 + seed * 0.01) * 0.06;
    float grave_mist = (1.0 - smoothstep(0.08, 0.80 + mist_noise * 0.13,
        length(mist_q * vec2(0.80, 3.0))))
        * (0.22 + mist_noise * 0.78) * formed * (1.0 - fade);
    float frost_motes = 0.0;
    for (int mote = 0; mote < 15; mote++) {
        float fi = float(mote);
        float identity = bone_hash(vec2(fi + 7.2, seed * 0.017));
        float mote_side = mod(fi, 2.0) < 1.0 ? -1.0 : 1.0;
        vec2 at = vec2(mote_side * (0.36 + identity * 0.48 + fade * 0.14),
            0.39 - mod(fi, 7.0) * 0.13 - formed * (0.06 + identity * 0.11));
        frost_motes += exp(-length(q - at) * (72.0 + identity * 58.0));
    }
    frost_motes *= formed * (1.0 - fade);
    float contact_frost = (1.0 - smoothstep(0.045, 0.34,
        length(q * vec2(0.88, 1.18))))
        * impact_gate * sin(clamp(p / 0.26, 0.0, 1.0) * 3.14159265);
    float floor_rim = (1.0 - smoothstep(0.018, 0.060,
        abs(length(ground_q * vec2(0.86, 3.8)) - (0.39 + p * 0.14))))
        * impact_gate * (1.0 - p);

    vec3 neutral_tint = clamp(tint, vec3(0.76), vec3(1.14));
    vec3 abyss = vec3(0.025, 0.07, 0.13) * neutral_tint;
    vec3 grave = vec3(0.12, 0.28, 0.43) * neutral_tint;
    vec3 frost = vec3(0.48, 0.92, 1.34) * neutral_tint;
    float fx_alpha = source_crown * 0.48 + source_mist * 0.24
        + grave_mist * 0.28 + frost_motes * 0.72
        + contact_frost * 0.25 + floor_rim * 0.27 + art_rim * 0.34;
    vec3 fx_color = (abyss * (source_mist + grave_mist)
        + grave * (grave_mist * 0.35)
        + frost * (source_crown + frost_motes + contact_frost + floor_rim + art_rim))
        / max(source_mist + grave_mist * 1.35 + source_crown + frost_motes
            + contact_frost + floor_rim + art_rim, 0.001);
    float alpha = art_alpha + fx_alpha * (1.0 - art_alpha);
    vec3 color = (art_color * art_alpha + fx_color * fx_alpha * (1.0 - art_alpha))
        / max(alpha, 0.001);
    float carrier_edge = smoothstep(0.0, 0.020, carrier_uv.x)
        * smoothstep(0.0, 0.020, carrier_uv.y)
        * smoothstep(0.0, 0.020, 1.0 - carrier_uv.x)
        * smoothstep(0.0, 0.020, 1.0 - carrier_uv.y);
    COLOR = vec4(color, min(alpha, 0.96) * carrier_edge * COLOR.a);
}
