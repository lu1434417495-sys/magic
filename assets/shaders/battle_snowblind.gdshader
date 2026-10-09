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
uniform vec3 tint : source_color = vec3(0.74, 0.94, 1.0);
varying vec2 local_uv;
varying vec2 map_position;

void vertex() {
    local_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    map_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 345.45)); p += dot(p, p + 34.345 + seed * 0.019);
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
    vec2 p = (local_uv - vec2(0.5, 0.58)) * vec2(2.8, 2.0);
    vec2 diagonal = vec2(p.x * 1.1 + p.y * .72, p.y - p.x * .25);
    float gust_noise = noise21(world * vec2(2.7, 5.1) + vec2(-elapsed * 2.2, elapsed * .6));
    float sheet = exp(-abs(sin(diagonal.x * 7.0 - elapsed * 8.0 + gust_noise * 2.1)) * 7.0);
    sheet *= smoothstep(1.05, .18, abs(diagonal.y + (gust_noise - .5) * .16));
    float snow_body = smoothstep(1.08, .28, abs(diagonal.y + (gust_noise - .5) * .20))
        * (.58 + .42 * noise21(diagonal * vec2(2.3, 4.8) + vec2(-elapsed * 1.8, elapsed)));
    float front = smoothstep(-.32, .61, travel - local_uv.x * .37);
    vec2 flake_grid = floor((world + diagonal) * vec2(15.0, 21.0) + vec2(-elapsed * 9.0, elapsed * 3.0));
    float flake = step(.91, hash21(flake_grid));
    float backlight = exp(-length(p * vec2(.52, 1.0)) * 1.8) * (.18 + contact * .55);
    vec3 indigo = vec3(.08, .18, .42);
    vec3 silver = vec3(.60, .86, 1.18) * tint;
    vec3 color = mix(indigo, vec3(.16, .58, 1.04), .42 + gust_noise * .44);
    color += silver * sheet * .35 + vec3(.36, .78, 1.20) * backlight * .38;
    color += silver * flake * .50;
    vec2 edge = smoothstep(vec2(0.0), vec2(.075), local_uv)
        * smoothstep(vec2(0.0), vec2(.075), vec2(1.0) - local_uv);
    float alpha = (sheet * .36 + snow_body * .48 + gust_noise * .09
        + flake * .13 + backlight * .15) * front;
    alpha *= edge.x * edge.y * smoothstep(0.0, .27, formation + travel)
        * (1.0 - smoothstep(.16, 1.0, dissipation));
    COLOR = vec4(color, min(alpha, .77) * COLOR.a);
}
