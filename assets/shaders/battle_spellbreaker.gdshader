shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float flight_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec2 origin = vec2(0.0);
uniform vec2 endpoint = vec2(1.0, 0.0);
uniform vec2 inscription_center = vec2(1.0, 0.0);
uniform vec2 source_ground = vec2(0.0);
uniform vec2 endpoint_ground = vec2(1.0, 0.0);
uniform vec2 direction = vec2(1.0, 0.0);
uniform float tile_width = 96.0;
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(1.0);
uniform float released = 1.0;
uniform float critical = 0.0;
uniform float blocked = 0.0;
uniform float shielded = 0.0;

varying vec2 world_position;
varying vec2 carrier_uv;

void vertex() {
    world_position = VERTEX;
    carrier_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
}

float hash21(vec2 p) {
    p = fract(p * vec2(139.17, 333.71));
    p += dot(p, p.yx + 31.19 + seed * 0.021);
    return fract(p.x * p.y);
}

float segment_distance(vec2 p, vec2 a, vec2 b) {
    vec2 ab = b - a;
    float along = clamp(dot(p - a, ab) / max(dot(ab, ab), 0.0001), 0.0, 1.0);
    return length(p - a - ab * along);
}

mat2 rotation(float angle) {
    float c = cos(angle);
    float s = sin(angle);
    return mat2(vec2(c, -s), vec2(s, c));
}

float ink_stroke(float distance_to_stroke, float width) {
    return 1.0 - smoothstep(width, width + 0.0045, distance_to_stroke);
}

float curved_letter(vec2 p, float variant) {
    float ring = ink_stroke(abs(length(p + vec2(0.004, -0.002)) - 0.050), 0.0048);
    float opening = smoothstep(-0.018, 0.028, p.x + sin(variant * 2.7) * 0.008);
    float stem = ink_stroke(segment_distance(p,
        vec2(-0.020, -0.052), vec2(0.025 + variant * 0.004, 0.048)), 0.0045);
    float hook = ink_stroke(abs(length(p - vec2(0.026, 0.030)) - 0.027), 0.0040)
        * smoothstep(-0.012, 0.020, p.y);
    return max(ring * opening, max(stem, hook));
}

float orbit_letters(vec2 q) {
    float letters = 0.0;
    for (int letter_index = 0; letter_index < 8; letter_index++) {
        float fi = float(letter_index);
        float angle = fi * 0.785398 + seed * 0.0007;
        vec2 radial = vec2(cos(angle), sin(angle));
        vec2 center = radial * vec2(0.435, 0.405);
        vec2 local = rotation(-angle - 1.570796) * (q - center);
        letters = max(letters, curved_letter(local * 1.15, mod(fi, 3.0) - 1.0));
    }
    return letters;
}

float central_calligraphy(vec2 q) {
    float stem_x = 0.026 * sin(q.y * 13.0 + 0.6)
        + 0.008 * sin(q.y * 31.0 - 0.8);
    float stem = ink_stroke(abs(q.x - stem_x), 0.0060)
        * (1.0 - smoothstep(0.19, 0.225, abs(q.y)));
    float crown = ink_stroke(abs(length(q - vec2(-0.018, -0.105)) - 0.092), 0.0060)
        * smoothstep(-0.075, 0.020, q.y + 0.105);
    float basin = ink_stroke(abs(length(q - vec2(0.016, 0.110)) - 0.086), 0.0060)
        * smoothstep(-0.018, 0.070, -(q.y - 0.110));
    float diagonal_one = ink_stroke(segment_distance(q,
        vec2(-0.145, -0.052), vec2(0.145, 0.046)), 0.0052);
    float diagonal_two = ink_stroke(segment_distance(q,
        vec2(-0.125, 0.075), vec2(0.125, -0.066)), 0.0048);
    float left_hook = ink_stroke(abs(length(q - vec2(-0.105, 0.005)) - 0.065), 0.0052)
        * smoothstep(-0.19, -0.060, q.x);
    float right_hook = ink_stroke(abs(length(q - vec2(0.105, -0.004)) - 0.065), 0.0052)
        * smoothstep(-0.19, -0.060, -q.x);
    return max(max(stem, crown), max(max(basin, diagonal_one),
        max(diagonal_two, max(left_hook, right_hook))));
}

float script_rows(vec2 q) {
    float rows = 0.0;
    for (int row_index = 0; row_index < 2; row_index++) {
        for (int column_index = 0; column_index < 3; column_index++) {
            float row = float(row_index);
            float column = float(column_index);
            vec2 center = vec2((column - 1.0) * 0.135,
                mix(-0.255, 0.255, row));
            vec2 local = q - center;
            local.x += sin(column * 2.1 + row * 1.7) * 0.010;
            float variant = mod(column + row * 2.0, 3.0) - 1.0;
            rows = max(rows, curved_letter(local * vec2(1.42, 1.30), variant));
        }
    }
    return rows;
}

float seal_lines(vec2 q) {
    float radius = length(q * vec2(1.0, 1.08));
    float outer_ring = ink_stroke(abs(radius - 0.355), 0.0052);
    float inner_ring = ink_stroke(abs(radius - 0.324), 0.0035);
    float cardinal_curl = 0.0;
    for (int curl_index = 0; curl_index < 4; curl_index++) {
        float angle = float(curl_index) * 1.570796 + 0.785398;
        vec2 center = vec2(cos(angle), sin(angle)) * vec2(0.265, 0.245);
        vec2 local = rotation(-angle) * (q - center);
        float curl = ink_stroke(abs(length(local - vec2(0.020, 0.0)) - 0.055), 0.0042)
            * smoothstep(-0.030, 0.030, local.y);
        cardinal_curl = max(cardinal_curl, curl);
    }
    return max(max(outer_ring, inner_ring),
        max(cardinal_curl, max(central_calligraphy(q), script_rows(q))));
}

float vellum_shape(vec2 q) {
    vec2 p = abs(q) - vec2(0.405, 0.350);
    float rounded = length(max(p, vec2(0.0))) + min(max(p.x, p.y), 0.0) - 0.055;
    float corners = 1.0 - smoothstep(0.0, 0.025, rounded);
    float soft_edge = 1.0 - smoothstep(0.355, 0.475, length(q * vec2(0.92, 1.08)));
    return corners * soft_edge;
}

float crack_curve(float y) {
    return 0.026 * sin(y * 10.0 + seed * 0.006)
        + 0.012 * sin(y * 27.0 - 1.1);
}

float complete_reveal(vec2 q, float progress) {
    float writing_order = clamp(0.42 + q.y * 0.52 + q.x * 0.08, 0.0, 0.72);
    return smoothstep(writing_order - 0.24, writing_order + 0.08, progress);
}

vec3 intact_manuscript(vec2 q, float reveal, float opacity) {
    float core = seal_lines(q) * complete_reveal(q, reveal) * opacity;
    float orbit = orbit_letters(q) * smoothstep(0.30, 0.76, reveal) * opacity;
    float vellum = vellum_shape(q) * smoothstep(0.06, 0.48, reveal) * opacity;
    return vec3(vellum, core, orbit);
}

vec3 torn_manuscript(vec2 q, float progress) {
    float tear = smoothstep(0.0, 0.72, progress);
    float fade = 1.0 - smoothstep(0.70, 1.0, progress);
    float spread = 0.008 + tear * (0.097 + tear * 0.195);
    float lift = tear * 0.052;
    float angle = tear * 0.16;

    vec2 left_source = rotation(angle) * (q - vec2(-spread, -lift));
    vec2 right_source = rotation(-angle) * (q - vec2(spread, lift * 0.72));
    float left_edge = crack_curve(left_source.y);
    float right_edge = crack_curve(right_source.y);
    float crack_half_width = 0.004 + tear * 0.014;
    float left_gate = 1.0 - smoothstep(left_edge - crack_half_width,
        left_edge + crack_half_width, left_source.x);
    float right_gate = smoothstep(right_edge - crack_half_width,
        right_edge + crack_half_width, right_source.x);

    float vellum = (vellum_shape(left_source) * left_gate
        + vellum_shape(right_source) * right_gate) * fade;
    float core = (seal_lines(left_source) * left_gate
        + seal_lines(right_source) * right_gate) * fade;
    float attached_letters = 1.0 - smoothstep(0.18, 0.42, progress);
    float orbit = (orbit_letters(left_source) * left_gate
        + orbit_letters(right_source) * right_gate) * fade * attached_letters;
    return vec3(vellum, core, orbit);
}

float unspooled_letters(vec2 q, float progress) {
    float unspool = smoothstep(0.20, 0.84, progress);
    float life = smoothstep(0.18, 0.30, progress)
        * (1.0 - smoothstep(0.72, 1.0, progress));
    float letters = 0.0;
    for (int letter_index = 0; letter_index < 8; letter_index++) {
        float fi = float(letter_index);
        float angle = fi * 0.785398 + seed * 0.0007;
        vec2 radial = vec2(cos(angle), sin(angle));
        vec2 tangent = vec2(-radial.y, radial.x);
        vec2 center = radial * vec2(0.435, 0.405);
        float piece_tear = smoothstep(0.0, 0.72, progress);
        float piece_spread = 0.008 + piece_tear * (0.097 + piece_tear * 0.195);
        float piece_lift = piece_tear * 0.052;
        float piece_angle = piece_tear * 0.16;
        float carried_rotation = 0.0;
        if (center.x < crack_curve(center.y)) {
            center = rotation(-piece_angle) * center + vec2(-piece_spread, -piece_lift);
            carried_rotation = piece_angle;
        } else {
            center = rotation(piece_angle) * center + vec2(piece_spread, piece_lift * 0.72);
            carried_rotation = -piece_angle;
        }
        center += radial * unspool * (0.18 + mod(fi, 2.0) * 0.07);
        center += tangent * sin(unspool * 2.8 + fi * 1.9) * unspool * 0.10;
        center += vec2(0.0, unspool * unspool * 0.13);
        vec2 local = rotation(-angle - 1.570796 + carried_rotation
            - unspool * (fi - 3.5) * 0.12)
            * (q - center);
        float scale = mix(1.0, 0.60, unspool);
        letters = max(letters, curved_letter(local / scale * 1.15, mod(fi, 3.0) - 1.0));
    }
    return letters * life;
}

float letter_sparks(vec2 q, float progress) {
    float sparks = 0.0;
    for (int spark_index = 0; spark_index < 18; spark_index++) {
        float fi = float(spark_index);
        float identity = hash21(vec2(fi * 2.73 + 0.4, seed * 0.017 + 7.1));
        float birth = 0.48 + identity * 0.20;
        float age = (progress - birth) / max(1.0 - birth, 0.01);
        float life = smoothstep(0.0, 0.045, age)
            * (1.0 - smoothstep(0.58, 1.0, age));
        float angle = fi * 2.39996 + identity * 1.4;
        vec2 flow = vec2(cos(angle), sin(angle));
        vec2 center = flow * age * (0.24 + identity * 0.34)
            + vec2(sin(age * 3.0 + fi) * 0.035, age * age * 0.17);
        sparks += exp(-length(q - center) * (72.0 + identity * 46.0)) * life;
    }
    return sparks;
}

void fragment() {
    float w = max(tile_width, 1.0);
    float p = clamp(phase_progress, 0.0, 1.0);
    float fp = clamp(flight_progress, 0.0, 1.0);
    bool charging = phase < 0.5;
    bool flying = phase >= 0.5 && phase < 1.5;
    bool impacting = phase >= 1.5 && phase < 2.5;
    bool missing = phase >= 2.5 && phase < 3.5;
    bool fizzing = phase >= 3.5;

    vec2 center = inscription_center;
    if (released > 0.5)
        center += vec2(0.0, w * 0.075);
    vec2 q = (world_position - center) / w;

    float reveal = charging ? smoothstep(0.02, 0.82, p) : 1.0;
    float lock_scale = flying ? mix(1.055, 1.0, smoothstep(0.0, 0.74, fp)) : 1.0;
    float intact_opacity = 0.0;
    if (charging)
        intact_opacity = smoothstep(0.02, 0.22, p);
    else if (flying)
        intact_opacity = 0.92 + sin(elapsed * 7.0) * 0.04;
    else if (missing)
        intact_opacity = 1.0 - smoothstep(0.10, 0.92, p);
    else if (fizzing)
        intact_opacity = 1.0 - smoothstep(0.0, 0.86, p);

    vec2 intact_q = q / lock_scale;
    if (missing)
        intact_q /= 1.0 + p * 0.055;
    if (fizzing) {
        intact_q = rotation(p * 0.18) * intact_q;
        intact_q /= max(0.48, 1.0 - p * 0.36);
    }
    vec3 manuscript = intact_manuscript(intact_q, reveal, intact_opacity);
    float loose_letters = 0.0;
    float sparks = 0.0;
    float crack_light = 0.0;
    if (impacting) {
        manuscript = torn_manuscript(q, p);
        loose_letters = unspooled_letters(q, p);
        sparks = letter_sparks(q, p);
        float crack = abs(q.x - crack_curve(q.y));
        crack_light = (1.0 - smoothstep(0.0025, 0.012 + p * 0.012, crack))
            * vellum_shape(q) * (1.0 - smoothstep(0.36, 0.80, p));
    }

    float ground_life = charging ? smoothstep(0.10, 0.82, p) * 0.22
        : flying ? 0.30
        : impacting ? (1.0 - smoothstep(0.55, 1.0, p)) * 0.42
        : missing ? intact_opacity * 0.16
        : intact_opacity * 0.10;
    vec2 ground_center = released > 0.5 ? endpoint_ground : source_ground;
    vec2 ground_q = (world_position - ground_center) / w * vec2(1.0, 3.8);
    float ground_glow = (1.0 - smoothstep(0.12, 0.55, length(ground_q))) * ground_life;

    vec3 deep_ink = vec3(0.012, 0.055, 0.072);
    vec3 jade_shadow = vec3(0.08, 0.55, 0.61);
    vec3 jade_mid = vec3(0.22, 0.94, 0.96);
    vec3 jade_light = vec3(0.66, 1.18, 1.10);
    vec3 old_gold = vec3(1.04, 0.71, 0.28);
    vec3 hot_gold = vec3(1.22, 0.98, 0.51);
    vec3 violet = vec3(0.50, 0.24, 0.72);
    if (blocked > 0.5 || shielded > 0.5) {
        jade_mid = mix(jade_mid, vec3(0.22, 0.55, 0.86), 0.42);
        jade_light = mix(jade_light, vec3(0.52, 0.78, 1.02), 0.38);
        hot_gold = mix(hot_gold, vec3(0.58, 0.77, 1.08), 0.36);
    }

    float vellum = min(manuscript.x, 1.0);
    float ink = min(manuscript.y, 1.0);
    float orbit = min(manuscript.z, 1.0);
    float ink_light = 0.5 + 0.5 * sin(q.y * 17.0 - q.x * 9.0 + elapsed * 2.2);
    float gold_vein = smoothstep(0.72, 0.96,
        0.5 + 0.5 * sin(q.x * 15.0 + q.y * 8.0 + seed * 0.009));
    vec3 jade_ink = mix(jade_shadow, jade_mid, 0.50 + ink_light * 0.35);
    jade_ink = mix(jade_ink, jade_light, pow(ink_light, 3.0) * 0.38);
    jade_ink = mix(jade_ink, hot_gold, gold_vein * 0.16);
    // Straight-alpha CanvasItem blending must not attenuate thin ink twice.
    // Mix the visible layers by coverage, then apply that coverage once.
    float vellum_alpha = vellum * 0.10;
    float ink_alpha = ink * (0.86 + critical * 0.04);
    float orbit_alpha = orbit * 0.78;
    float loose_alpha = loose_letters * 0.76;
    float spark_alpha = sparks * 0.82;
    float crack_alpha = crack_light * 0.58;
    float ground_alpha = ground_glow * 0.13;
    float alpha = vellum_alpha + ink_alpha + orbit_alpha + loose_alpha
        + spark_alpha + crack_alpha + ground_alpha;
    vec3 color = (deep_ink * vellum_alpha + jade_ink * ink_alpha
        + old_gold * orbit_alpha + mix(hot_gold, violet, 0.22) * loose_alpha
        + hot_gold * spark_alpha + jade_light * crack_alpha
        + vec3(0.10, 0.42, 0.45) * ground_alpha) / max(alpha, 0.001);
    color *= clamp(tint, vec3(0.82), vec3(1.12));
    float carrier_edge = smoothstep(0.0, 0.020, carrier_uv.x)
        * smoothstep(0.0, 0.020, carrier_uv.y)
        * smoothstep(0.0, 0.020, 1.0 - carrier_uv.x)
        * smoothstep(0.0, 0.020, 1.0 - carrier_uv.y);
    COLOR = vec4(color, min(alpha, 0.88) * carrier_edge * COLOR.a);
}
