shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float travel : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec2 map_origin = vec2(0.0);
uniform vec2 flow_direction = vec2(1.0, 0.0);
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(0.94, 0.97, 1.0);
varying vec2 local_uv;
varying vec2 map_position;

void vertex() {
    local_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    map_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 345.45));
    p += dot(p, p + 34.345 + seed * 0.021);
    return fract(p.x * p.y);
}

vec3 spectrum(float x) {
    return 0.53 + 0.51 * cos(6.28318 * (x + vec3(0.00, 0.33, 0.67)));
}

void fragment() {
    vec2 direction = length(flow_direction) > 0.001 ? normalize(flow_direction) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    vec2 world = vec2(dot(map_position, direction), dot(map_position, tangent));
    vec2 p = (local_uv - vec2(0.5, 0.58)) * vec2(2.8, 2.2);
    float fan = abs(p.y) / max(0.24, p.x + 1.35);
    float ray_index = floor((p.y + p.x * 0.11) * 7.0 + seed * 0.03);
    float ray = exp(-abs(fract((p.y + p.x * 0.11) * 7.0 + seed * 0.03) - 0.5) * 11.0);
    float envelope = smoothstep(1.1, 0.38, fan) * smoothstep(-1.35, -0.45, p.x)
        * smoothstep(1.35, 0.45, p.x);
    float front = smoothstep(-0.32, 0.62, travel - local_uv.x * 0.38);
    float light_body = 0.72 + 0.28 * sin((p.y + world.y) * 8.0 + elapsed * 2.4);
    float facet = step(0.88, hash21(floor((world + p) * 19.0 + elapsed * vec2(2.1, -1.4))));
    float flash = exp(-length(p * vec2(0.55, 1.0)) * 2.4) * contact;
    vec3 rainbow = spectrum(ray_index * 0.083 + floor(world.x * 4.0) * 0.027);
    vec3 silver = mix(tint, vec3(1.22), 0.55);
    vec3 color = rainbow * (0.86 + ray * 0.46);
    color += silver * pow(ray, 7.0) * 0.24;
    color += silver * facet * 0.45 + vec3(1.25) * flash * 0.35;
    vec2 edge = smoothstep(vec2(0.0), vec2(0.075), local_uv)
        * smoothstep(vec2(0.0), vec2(0.075), vec2(1.0) - local_uv);
    float alpha = (light_body * 0.46 + ray * 0.36 + facet * 0.10 + flash * 0.16)
        * envelope * front;
    alpha *= edge.x * edge.y * smoothstep(0.0, 0.26, formation + travel)
        * (1.0 - smoothstep(0.14, 1.0, dissipation));
    COLOR = vec4(color, min(alpha, 0.80) * COLOR.a);
}
