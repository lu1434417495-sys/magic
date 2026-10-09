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
float crystal_hash(vec2 p) {
    p = fract(p * vec2(127.1, 311.7)); p += dot(p, p + 33.31 + seed * 29.0); return fract(p.x * p.y);
}
float crystal_noise(vec2 p) {
    vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(crystal_hash(i), crystal_hash(i + vec2(1.0, 0.0)), f.x),
        mix(crystal_hash(i + vec2(0.0, 1.0)), crystal_hash(i + vec2(1.0)), f.x), f.y);
}
void fragment() {
    vec2 p = local_position;
    float formed = smoothstep(0.03, 0.92, formation);
    float fade = 1.0 - smoothstep(0.03, 1.0, dissipation);
    float slam = contact_active * sin(min(contact * 5.0, 1.0) * 3.14159265);
    float shock = contact_active * exp(-contact * 9.0);
    float split = dissipation * dissipation;
    vec2 body_p = p; body_p.x *= -facing_sign;
    body_p.x += (body_p.y + 0.16) * slam * 0.07;
    body_p.y -= 0.14 * slam + (1.0 - formed) * 0.16;
    vec2 art_uv = (body_p - vec2(-0.69, -1.20)) / vec2(1.38, 1.39);
    vec2 shard = floor(art_uv * vec2(9.0, 11.0));
    float shard_random = crystal_hash(shard);
    art_uv += vec2((shard_random - 0.5) * 0.34, -0.12 - shard_random * 0.18) * split;
    vec4 art = texture(construct_texture, art_uv);
    float bounds = step(0.0, art_uv.x) * step(art_uv.x, 1.0) * step(0.0, art_uv.y) * step(art_uv.y, 1.0);
    float reveal_line = 1.02 - formed * 1.20;
    float reveal = smoothstep(reveal_line - 0.04, reveal_line + 0.06, art_uv.y + crystal_noise(art_uv * 18.0) * 0.035);
    float dissolve = smoothstep(dissipation * 1.28 - 0.18, dissipation * 1.28 + 0.12, crystal_noise(art_uv * 38.0));
    float alpha_art = art.a * bounds * reveal * dissolve * fade * primary_weight * 0.78;
    float glint_band = exp(-pow(art_uv.y + art_uv.x * 0.45 - fract(elapsed * 0.25) * 1.65, 2.0) * 740.0);
    vec3 color_art = mix(art.rgb, vec3(0.46, 0.86, 1.12), 0.13) + vec3(0.18, 0.33, 0.37) * (glint_band + shock * 0.35);
    vec2 floor_p = vec2(p.x, (p.y - 0.045) * 2.65);
    float r = length(floor_p), a = atan(floor_p.y, floor_p.x);
    float ground_pool = exp(-r * r * 20.0) * (0.14 + primary_weight * 0.13);
    float pressure = exp(-abs(r - (0.11 + contact * 0.65)) * 42.0) * contact_active * exp(-contact * 5.2);
    float fractures = exp(-abs(sin(a * 3.0 + seed * 1.8)) * 50.0) * smoothstep(0.05, 0.13, r)
        * (1.0 - smoothstep(0.24, 0.48, r)) * contact_active * exp(-contact * 3.8);
    float floor_alpha = (ground_pool + pressure * 0.44 + fractures * 0.55) * formed * fade;
    // The surrounding committed cells carry brief refractions, not nine duplicate guardians.
    float chips = 0.0; vec3 chip_energy = vec3(0.0);
    for (int i = 0; i < 9; i++) {
        float fi = float(i), h = crystal_hash(vec2(float(i), 8.2));
        float ang = fi * 2.3999 + seed * 3.0;
        float spread = 0.12 + 0.18 * h + contact * 0.16;
        vec2 center = vec2(cos(ang) * spread, sin(ang) * spread * 0.32
            - sin(min(contact * 2.1 + 0.15, 1.0) * 3.14159265) * (0.10 + h * 0.25));
        vec2 q = p - center; q.x += q.y * (h - 0.5) * 0.52;
        float size = 0.006 + h * 0.006;
        float facet = abs(q.x) / size + abs(q.y) / (size * (2.6 + h * 2.4));
        float chip = (1.0 - smoothstep(0.76, 1.10, facet)) * contact_active * exp(-contact * 3.2) * formed * fade;
        vec3 shard_color = mix(vec3(0.09, 0.32, 0.48), vec3(0.78, 1.16, 1.24), smoothstep(-size * 0.5, size * 0.1, q.x));
        chips += chip; chip_energy += shard_color * chip;
    }
    float mist = exp(-r * r * 12.0) * crystal_noise(floor_p * 14.0 + vec2(elapsed * 0.2))
        * contact_active * exp(-contact * 4.0) * 0.22 * fade;
    vec3 energy = vec3(0.19, 0.66, 0.91) * floor_alpha + vec3(0.64, 0.96, 1.06) * mist + chip_energy;
    float fx_alpha = clamp(floor_alpha + chips + mist, 0.0, 0.82);
    float alpha = alpha_art + fx_alpha * (1.0 - alpha_art);
    vec3 color = (color_art * alpha_art + energy * (1.0 - alpha_art)) / max(alpha, 0.001);
    vec2 edge = smoothstep(vec2(0.0), vec2(0.025), UV) * smoothstep(vec2(0.0), vec2(0.025), vec2(1.0) - UV);
    COLOR = vec4(color, alpha * edge.x * edge.y);
}
