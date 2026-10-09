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
uniform vec3 tint : source_color = vec3(1.0, 0.30, 0.03);
varying vec2 local_uv;
varying vec2 map_position;

void vertex() {
    local_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    map_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 345.45)); p += dot(p, p + 34.345 + seed * 0.017);
    return fract(p.x * p.y);
}

float noise21(vec2 p) {
    vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1,0)), f.x),
        mix(hash21(i + vec2(0,1)), hash21(i + vec2(1,1)), f.x), f.y);
}

void fragment() {
    vec2 direction = length(flow_direction) > 0.001 ? normalize(flow_direction) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    vec2 world = vec2(dot(map_position, direction), dot(map_position, tangent));
    vec2 p = (local_uv - vec2(0.5, 0.75)) * vec2(2.7, 2.6);
    float turbulence = noise21(vec2(world.y * 5.0 + p.x * 2.2, p.y * 5.0 - elapsed * 5.2));
    float crest = sin((world.x + p.x) * 5.4 - elapsed * 8.0 + turbulence * 2.5) * 0.12;
    float ground = exp(-abs(p.y - crest) * 3.8);
    float tongues = smoothstep(0.62, 0.92, turbulence) * smoothstep(0.38, -0.75, p.y - crest);
    float rolling_body = exp(-abs(p.y - crest + 0.10) * 1.55)
        * smoothstep(-1.38, -0.55, p.x) * smoothstep(1.38, 0.55, p.x);
    float front = smoothstep(-0.34, 0.60, travel - local_uv.x * 0.36);
    float contact_glow = exp(-length(p * vec2(0.48, 1.0)) * 1.9) * contact;
    float heat = noise21(world * vec2(4.2, 7.0) + vec2(-elapsed * 2.4, elapsed * .7));
    vec3 ember = mix(vec3(0.30, 0.015, 0.002), tint * 1.16, ground);
    vec3 color = mix(ember, vec3(1.28, 0.88, 0.18), tongues * .82 + heat * .16);
    color += mix(vec3(.58, .025, .002), vec3(1.24, .43, .025), heat)
        * rolling_body * .74;
    color += vec3(1.25, .44, .04) * contact_glow * .52;
    vec2 edge = smoothstep(vec2(0.0), vec2(0.07), local_uv)
        * smoothstep(vec2(0.0), vec2(0.07), vec2(1.0) - local_uv);
    float alpha = (ground * .44 + rolling_body * .24 + tongues * .31
        + contact_glow * .17) * front;
    alpha *= edge.x * edge.y * smoothstep(0.0, .26, formation + travel)
        * (1.0 - smoothstep(.18, 1.0, dissipation));
    COLOR = vec4(color, min(alpha, .68) * COLOR.a);
}
