shader_type canvas_item;
render_mode unshaded;
uniform float elapsed = 0.0;
uniform float formation = 0.0;
uniform float contact = 0.0;
uniform float contact_active = 0.0;
uniform float dissipation = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform float primary_weight = 1.0;
uniform float facing_sign = 1.0;
uniform vec3 tint : source_color = vec3(1.0);
uniform sampler2D construct_texture : source_color, filter_linear_mipmap, repeat_disable;
varying vec2 local_position;
void vertex() { local_position = VERTEX / max(1.0, tile_scale); }
float arcane_hash(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 31.17 + seed * 41.0);
    return fract(p.x * p.y);
}
float arcane_noise(vec2 p) {
    vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(arcane_hash(i), arcane_hash(i + vec2(1.0, 0.0)), f.x),
        mix(arcane_hash(i + vec2(0.0, 1.0)), arcane_hash(i + vec2(1.0)), f.x), f.y);
}
void fragment() {
    vec2 p = local_position;
    float formed = smoothstep(0.0, 0.76, formation);
    float fade = 1.0 - smoothstep(0.06, 1.0, dissipation);
    float strike = contact_active * exp(-contact * 11.0);
    float shimmer = arcane_noise(p * 12.0 + vec2(elapsed * 0.21, -elapsed * 0.48));
    vec2 object_p = p; object_p.x *= facing_sign;
    object_p.y += 0.025 * sin(elapsed * 4.6 + seed * 2.0) * formed - strike * 0.045;
    vec2 art_uv = (object_p - vec2(-0.66, -1.15)) / vec2(1.32, 1.30);
    float split = dissipation * dissipation;
    vec2 plate = floor(art_uv * vec2(7.0, 8.0));
    art_uv.x += (arcane_hash(plate) - 0.5) * split * 0.26;
    art_uv.y += split * (0.07 + arcane_hash(plate + 8.0) * 0.11);
    vec4 art = texture(construct_texture, art_uv);
    float bounds = step(0.0, art_uv.x) * step(art_uv.x, 1.0) * step(0.0, art_uv.y) * step(art_uv.y, 1.0);
    float reveal_line = 1.02 - formed * 1.16;
    float reveal = smoothstep(reveal_line - 0.025, reveal_line + 0.055, art_uv.y + shimmer * 0.018);
    float assemble_edge = exp(-abs(art_uv.y - reveal_line) * 65.0) * (1.0 - smoothstep(0.76, 1.0, formed));
    float dissolve = smoothstep(dissipation * 1.25 - 0.18, dissipation * 1.25 + 0.08, arcane_noise(art_uv * 32.0));
    float art_alpha = art.a * bounds * reveal * dissolve * primary_weight * fade * 0.85;
    vec3 art_color = art.rgb * vec3(0.94, 0.92, 1.06) + vec3(0.36, 0.18, 0.70) * strike
        + vec3(0.52, 0.34, 0.86) * assemble_edge;
    // Only the selected origin owns a complete construct; the other cells have a low wake.
    vec2 floor_p = vec2(p.x, (p.y - 0.02) * 2.8);
    float r = length(floor_p), a = atan(floor_p.y, floor_p.x);
    float pool = exp(-r * r * 19.0) * (0.16 + primary_weight * 0.13);
    float curl = exp(-abs(r - (0.22 + 0.026 * sin(a * 3.0 + elapsed * 1.7))) * 52.0)
        * pow(0.5 + 0.5 * sin(a * 3.0 - elapsed * 1.2), 3.0);
    float wake = exp(-abs(r - (0.10 + contact * 0.58)) * 35.0) * contact_active * exp(-contact * 4.8);
    float sigil = exp(-abs(r - 0.34) * 130.0) * smoothstep(0.55, 0.95, sin(a * 15.0 + seed * 7.0)) * primary_weight;
    float floor_light = (pool + curl * 0.32 + sigil * 0.24 + wake * 0.62) * formed * fade;
    vec2 core = p - vec2(0.02 * facing_sign, -0.67);
    float corona = exp(-dot(core, core) * 70.0) * primary_weight * formed * fade * (0.18 + strike * 0.55);
    float plume = exp(-pow(p.x + sin(p.y * 11.0 + elapsed * 3.0) * 0.034, 2.0) * 580.0)
        * smoothstep(-1.28, -0.99, p.y) * (1.0 - smoothstep(-0.74, -0.54, p.y))
        * strike * primary_weight * (0.5 + shimmer * 0.5);
    float motes = 0.0;
    for (int i = 0; i < 15; i++) {
        float fi = float(i), h = arcane_hash(vec2(float(i), 3.7));
        float t = fract(elapsed * (0.24 + h * 0.14) + h);
        vec2 center = vec2(sin(fi * 2.39 + t * 2.1) * (0.12 + h * 0.30), -t * (0.30 + primary_weight * 0.58) + 0.05);
        float size = 0.004 + h * 0.006;
        vec2 delta = (p - center) / vec2(size, size * 1.7);
        motes += exp(-dot(delta, delta)) * sin(t * 3.14159265);
    }
    motes *= formed * fade * (0.24 + primary_weight * 0.32);
    vec3 energy = vec3(0.42, 0.15, 0.86) * floor_light + vec3(1.05, 0.73, 1.28) * (corona + plume * 0.72)
        + vec3(1.14, 0.88, 0.60) * motes;
    float light_alpha = clamp(floor_light + corona + plume * 0.65 + motes, 0.0, 0.88);
    float alpha = art_alpha + light_alpha * (1.0 - art_alpha);
    vec3 color = (art_color * art_alpha + energy * (1.0 - art_alpha)) / max(alpha, 0.001);
    vec2 edge = smoothstep(vec2(0.0), vec2(0.025), UV) * smoothstep(vec2(0.0), vec2(0.025), vec2(1.0) - UV);
    COLOR = vec4(color, alpha * edge.x * edge.y);
}
