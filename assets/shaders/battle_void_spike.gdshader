shader_type canvas_item;
render_mode unshaded;
uniform float elapsed = 0.0;
uniform float growth : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec2 flow_direction = vec2(1.0, 0.0);
uniform vec3 tint : source_color = vec3(.42, .08, .76);
varying vec2 local_position;
void vertex() { local_position = VERTEX / max(1.0, tile_scale); }
float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 37.17 + seed * 23.0);
    return fract(p.x * p.y);
}
float noise21(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1,0)), f.x),
        mix(hash21(i + vec2(0,1)), hash21(i + vec2(1)), f.x), f.y);
}
float fbm(vec2 p) {
    return noise21(p) * .56 + noise21(p * 2.03 + 17.4) * .29
        + noise21(p * 4.17 + 43.2) * .15;
}
// Three unequal tears: a broken luminous lip enclosing dark moving matter.
float tear(vec2 p, float offset, float height, float width, float salt) {
    float y = -p.y / height;
    float envelope = pow(max(0.0, sin(clamp(y, 0.0, 1.0) * 3.141592)), .72);
    float lean = (noise21(vec2(salt, seed * 9.0)) - .5) * y * .14;
    float rough = fbm(vec2(y * 8.3, salt + seed * 31.0));
    float spine = offset + lean + (rough - .5) * .075;
    float pinch = mix(1.0, .08, smoothstep(.10, .84, contact));
    float half_width = width * envelope * pinch * smoothstep(.0, .58, growth) * (.68 + rough * .66);
    float ends = smoothstep(-.02, .04, y) * (1.0 - smoothstep(.90, 1.03, y));
    return (half_width - abs(p.x - spine)) * ends - (1.0 - ends);
}
void fragment() {
    vec2 p = local_position;
    float variation = hash21(vec2(seed * 31.0, 8.7));
    float lip_distance = max(tear(p, -.035, .57 + variation * .22, .09, 2.7),
        max(tear(p, -.21, .30 + variation * .20, .045, 5.1),
            tear(p, .20, .38 + variation * .15, .052, 9.4)));
    float body = smoothstep(-.008, .014, lip_distance);
    float rim = exp(-abs(lip_distance) * 135.0);
    float haze = exp(-abs(lip_distance) * 24.0);
    vec2 flow = p * vec2(13.0, 9.0);
    flow.y += elapsed * .63;
    flow.x += fbm(flow * .35 + seed * 11.0) * 1.25;
    float cloud = fbm(flow);
    float filament = pow(max(0.0, sin(cloud * 18.0 + p.y * 16.0 - elapsed * 3.5)), 9.0);
    float light_break = .35 + .65 * smoothstep(.26, .76, fbm(p * 22.0 + seed * 17.0));
    vec3 interior = mix(vec3(.021, .008, .042), vec3(.12, .035, .24), cloud);
    interior += vec3(.20, .05, .40) * filament * .22;
    vec3 lit_lip = mix(vec3(.38, .08, .64), vec3(.84, .58, .98), light_break);
    vec3 color = mix(tint * .42, interior, body);
    color = mix(color, lit_lip, rim * .88);
    color += vec3(.19, .045, .34) * haze * .18;
    float fade = smoothstep(.02, .30, growth) * (1.0 - smoothstep(.28, 1.0, dissipation));
    vec2 edge = smoothstep(vec2(0.0), vec2(.10), UV)
        * smoothstep(vec2(0.0), vec2(.10), vec2(1.0) - UV);
    float alpha = clamp(body * .80 + rim * .75 + haze * .20, 0.0, .90);
    COLOR = vec4(color, alpha * fade * edge.x * edge.y * COLOR.a);
}
