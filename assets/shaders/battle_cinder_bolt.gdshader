shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float phase = 0.0;
uniform float phase_progress : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_width = 96.0;
uniform vec3 tint : source_color = vec3(1.0, 0.28, 0.025);
uniform vec2 local_origin = vec2(0.0);
uniform vec2 flow_direction = vec2(1.0, 0.0);
varying vec2 cinder_position;

void vertex() {
    cinder_position = (VERTEX - local_origin) / max(tile_width, 1.0);
}

float hash_cinder(vec2 p) {
    p = fract(p * vec2(127.91, 311.37));
    p += dot(p, p.yx + 29.31 + seed * 0.019);
    return fract(p.x * p.y);
}

float noise_cinder(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash_cinder(i), hash_cinder(i + vec2(1.0, 0.0)), f.x),
        mix(hash_cinder(i + vec2(0.0, 1.0)), hash_cinder(i + vec2(1.0)), f.x), f.y);
}

void fragment() {
    vec4 source = COLOR;
    vec2 direction = normalize(flow_direction + vec2(0.0001, 0.0));
    vec2 normal = vec2(-direction.y, direction.x);
    vec2 oriented = vec2(dot(cinder_position, direction), dot(cinder_position, normal));
    vec2 flow = vec2(oriented.x * 8.7 - elapsed * 2.6,
        oriented.y * 13.0 + sin(oriented.x * 11.0 - elapsed * 8.0) * 0.56);
    float broad = noise_cinder(flow);
    float wisps = noise_cinder(flow * 2.17 + vec2(7.4, -4.2));
    float grain = hash_cinder(floor(flow * 3.4));
    float strobe = 0.82 + 0.18 * sin(elapsed * 24.0 + broad * 8.0);
    float flight = step(0.5, phase) * (1.0 - step(1.5, phase));
    float burst = step(1.5, phase) * (1.0 - step(2.5, phase));
    float axial_glow = exp(-abs(oriented.y) * 8.4) * exp(-abs(oriented.x) * 2.6);
    float turbulence = broad * 0.62 + wisps * 0.38;
    float heat = clamp(0.28 + turbulence * 0.35 + axial_glow * 0.42
        + flight * 0.10 + burst * (1.0 - phase_progress) * 0.24, 0.0, 1.0);
    vec3 orange = max(tint, vec3(1.0, 0.24, 0.018));
    vec3 white_hot = vec3(1.76, 1.19, 0.43);
    float authored_core = smoothstep(0.34, 0.92, source.g);
    vec3 color = source.rgb * (0.92 + heat * strobe * 0.42);
    color += orange * turbulence * (0.08 + flight * 0.06);
    color += white_hot * authored_core * (0.34 + axial_glow * 0.30);
    color += white_hot * burst * grain * (1.0 - phase_progress) * 0.10;
    float soft_bloom = min(1.0, 0.92 + turbulence * 0.06 + axial_glow * 0.08);
    COLOR = vec4(color, source.a * soft_bloom);
}
