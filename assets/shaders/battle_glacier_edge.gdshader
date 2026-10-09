shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float growth : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec2 edge_direction = vec2(1.0, 0.0);
uniform vec3 tint : source_color = vec3(0.34, 0.88, 1.0);
varying vec2 local_position;

void vertex() {
    local_position = VERTEX / max(tile_scale, 1.0);
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 31.47 + seed * 21.0);
    return fract(p.x * p.y);
}

void fragment() {
    vec2 dir = length(edge_direction) > 0.001 ? normalize(edge_direction) : vec2(1.0, 0.0);
    vec2 tan_dir = vec2(-dir.y, dir.x);
    vec2 p = vec2(dot(local_position, tan_dir), local_position.y);
    float facets = abs(fract(p.x * 8.0 + p.y * 3.8 + seed * 11.0) - 0.5);
    float facet_line = 1.0 - smoothstep(0.030, 0.090, facets);
    float caustic = sin(p.x * 31.0 - p.y * 17.0 + elapsed * 2.3 + seed * 19.0) * 0.5 + 0.5;
    float plume = exp(-pow((p.y + 0.16) / 0.42, 2.0))
        * (0.55 + 0.45 * sin(p.x * 14.0 + elapsed * 1.7));
    float flash = exp(-contact * 13.0) * step(0.001, contact);
    float formed = smoothstep(0.03, 0.50, growth);
    float fade = 1.0 - smoothstep(0.08, 1.0, dissipation);
    vec3 cool = mix(vec3(0.08, 0.42, 0.78), tint * 1.20, caustic);
    cool += vec3(0.70, 1.08, 1.26) * facet_line * 0.55;
    cool += vec3(0.82, 1.16, 1.32) * flash * 0.65;
    float opacity = (plume * 0.10 + facet_line * 0.08 + flash * 0.05) * formed * fade;
    COLOR = vec4(cool, opacity * COLOR.a);
}
