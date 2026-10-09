shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress = 0.0;
uniform float seed = 0.0;
uniform vec2 origin = vec2(0.0);
uniform vec2 endpoint = vec2(1.0, 0.0);
uniform float tile_width = 96.0;
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(1.0);
uniform float released = 1.0;
uniform float critical = 0.0;
uniform float blocked = 0.0;
uniform float shielded = 0.0;
varying vec2 local_position;
varying vec2 local_uv;

void vertex() {
    local_position = VERTEX;
    local_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
}

float memory_hash(float n) {
    return fract(sin(n * 127.1 + seed * 0.017) * 43758.5453);
}

mat2 rotate_memory(float angle) {
    float c = cos(angle);
    float s = sin(angle);
    return mat2(vec2(c, s), vec2(-s, c));
}

float stroke_distance(vec2 q, vec2 a, vec2 b) {
    vec2 d = b - a;
    return length(q - a - d * clamp(dot(q - a, d) / max(dot(d, d), 0.00001), 0.0, 1.0));
}

void fragment() {
    float w = max(tile_width, 1.0);
    float p = clamp(phase_progress, 0.0, 1.0);
    bool charge = phase < 0.5;
    bool gathering = phase >= 0.5 && phase < 1.5;
    bool impact = phase >= 1.5 && phase < 2.5;
    bool miss = phase >= 2.5 && phase < 3.5;
    bool fizzle = phase >= 3.5;

    // The hand focus is stationary; it never becomes a travelling projectile.
    vec2 hand = (local_position - origin) / w;
    float hand_life = charge ? sin(p * 1.5707963) : (fizzle ? 1.0 - p : 0.0);
    float hand_point = exp(-length(hand) * 58.0) * hand_life;
    float hand_wisp = exp(-pow(length(hand * vec2(1.4, 0.7)) / 0.13, 2.0))
        * (0.45 + 0.55 * sin(hand.y * 24.0 + elapsed * 4.0)) * hand_life;

    vec2 q = (local_position - endpoint) / w;
    float assemble = charge ? smoothstep(0.36, 1.0, p) * 0.48
        : (gathering ? 0.48 + 0.52 * p : 1.0);
    float inward = gathering ? p * p * (3.0 - 2.0 * p) : (charge ? 0.0 : 1.0);
    float life = released * (fizzle ? 0.0 : (charge || gathering ? assemble
        : 1.0 - smoothstep(0.44, 1.0, p)));
    float arcs = 0.0;
    float arc_edge = 0.0;
    float memory_ink = 0.0;
    float needles = 0.0;
    float dust = 0.0;

    // Three uneven memory crescents curl around the head and contract locally.
    // Each retains its own angle and curved strokes as it unfurls on recovery.
    for (int fragment_index = 0; fragment_index < 3; fragment_index++) {
        float i = float(fragment_index);
        float identity = memory_hash(i + 4.1);
        float angle = i * 2.0943951 + 0.35 + inward * (i == 1.0 ? -0.9 : 0.64);
        float radius = 0.30 - inward * 0.19 + i * 0.025;
        vec2 drift = vec2(0.0);
        if (impact || miss) {
            float peel = smoothstep(0.06, 0.74, p);
            radius += peel * (miss ? 0.25 : 0.12);
            angle += peel * (identity - 0.5) * 1.8;
            drift = vec2((identity - 0.5) * p * 0.13, -p * p * 0.18);
        }
        vec2 r = rotate_memory(-angle) * (q - drift);
        r.y *= 1.16;
        float theta = atan(r.y, r.x);
        float window = smoothstep(-0.67, -0.48, theta)
            * (1.0 - smoothstep(0.65, 0.91, theta));
        float curl = radius + 0.018 * sin(theta * 4.0 + i);
        float d = abs(length(r) - curl);
        float outline = exp(-pow(d / 0.010, 1.6)) * window;
        float body = exp(-pow(d / 0.035, 1.8)) * window;
        arcs += body * life * (0.58 + identity * 0.22);
        arc_edge += outline * life;
        float written = smoothstep(0.22, 0.6, sin(theta * 32.0 + i * 2.4));
        memory_ink += exp(-pow((d - 0.02) / 0.006, 2.0)) * written * window * life;

        // The gold needles only move within this head-sized formation.
        // Their tips reach its center exactly as the frozen contact begins.
        float point_radius = mix(0.21, 0.0, inward);
        float needle_life = life * (impact ? 1.0 - smoothstep(0.02, 0.24, p)
            : (miss ? 1.0 - smoothstep(0.0, 0.17, p) : 1.0));
        vec2 tip = vec2(point_radius, 0.0);
        vec2 tail = tip + vec2(0.065 + inward * 0.055, 0.0);
        float nd = stroke_distance(r, tip, tail);
        needles += exp(-pow(nd / 0.0045, 1.5)) * needle_life;
    }

    if (impact || miss) {
        for (int mote = 0; mote < 9; mote++) {
            float i = float(mote);
            float identity = memory_hash(i + 17.3);
            float angle = i * 2.399963;
            float radius = 0.09 + p * (0.10 + identity * 0.12);
            vec2 at = vec2(cos(angle), sin(angle) * 0.7) * radius;
            at.y -= p * p * (0.10 + identity * 0.19);
            float fade = smoothstep(0.10, 0.30, p) * (1.0 - smoothstep(0.52, 0.95, p));
            dust += exp(-length(q - at) * (100.0 + identity * 40.0)) * fade;
        }
    }
    float pulse = impact ? exp(-p * 13.0) : 0.0;
    float inward_flash = exp(-length(q * vec2(1.0, 1.9)) * 25.0) * pulse;
    float echo = 0.0;
    if (impact) {
        vec2 e = q + vec2(0.0, p * 0.065);
        float er = length(e * vec2(1.0, 1.25));
        float eangle = atan(e.y, e.x);
        echo = exp(-pow((er - (0.12 + p * 0.13)) / 0.012, 2.0))
            * pow(max(0.0, sin(eangle * 3.0 + p * 2.5)), 2.0)
            * (1.0 - smoothstep(0.22, 0.72, p));
    }

    vec3 purple = vec3(0.38, 0.15, 0.72) * clamp(tint, vec3(0.78), vec3(1.10));
    vec3 lilac = vec3(0.82, 0.66, 1.16);
    vec3 gold = vec3(1.20, 0.86, 0.38);
    if (blocked > 0.5 || shielded > 0.5) gold = vec3(0.52, 0.84, 1.14);
    float violet_weight = arcs * 0.66 + hand_wisp * 0.24 + echo * 0.24;
    float edge_weight = arc_edge * 0.66 + memory_ink * 0.35 + dust * 0.74;
    float gold_weight = needles * 0.91 + inward_flash * (0.48 + critical * 0.15) + hand_point * 0.62;
    float weight = violet_weight + edge_weight + gold_weight;
    vec3 color = (purple * violet_weight + lilac * edge_weight + gold * gold_weight)
        / max(weight, 0.001);
    vec2 edge = smoothstep(vec2(0.0), vec2(0.03), local_uv)
        * smoothstep(vec2(0.0), vec2(0.03), 1.0 - local_uv);
    // Keep upper glows clear of the health bar above the frozen head anchor.
    float head_clearance = 1.0 - smoothstep(0.20, 0.27, -q.y);
    float local_weight = weight - hand_wisp * 0.24 - hand_point * 0.62;
    float alpha = clamp(local_weight * head_clearance + hand_wisp * 0.24 + hand_point * 0.62, 0.0, 0.88);
    COLOR = vec4(color, alpha * edge.x * edge.y * COLOR.a);
}
