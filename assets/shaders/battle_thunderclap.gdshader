shader_type canvas_item;
render_mode unshaded;

uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float descent : hint_range(0.0, 1.0) = 0.0;
uniform float shell : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform vec3 tint = vec3(0.45, 0.72, 1.0);
uniform vec2 flow_dir = vec2(1.0, 0.0);
uniform vec2 map_origin = vec2(0.0);
uniform float tile_scale = 96.0;
varying vec2 cloud_uv;

void vertex() {
    cloud_uv = (VERTEX / max(tile_scale, 1.0) - vec2(-0.49, -0.24)) / vec2(0.98, 0.44);
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y);
}

float noise21(vec2 p) {
    vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
        mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0)), f.x), f.y);
}

float fbm(vec2 p) {
    float n = noise21(p) * .56; p = p * 2.07 + vec2(13.7, 5.1);
    n += noise21(p) * .29; p = p * 2.13 + vec2(2.4, 17.9); return n + noise21(p) * .15;
}

void fragment() {
    vec2 p = (cloud_uv - vec2(.5, .52)) * vec2(2.0, 2.0);
    vec2 dir = length(flow_dir) > .001 ? normalize(flow_dir) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-dir.y, dir.x);
    vec2 world = map_origin / max(tile_scale, 1.0);
    float outward = dot(p, dir);
    float across = dot(p, tangent);
    vec2 curl = vec2(across * 2.35 - elapsed * 2.8,
        outward * 1.55 + sin(elapsed * 3.4 + seed) * .12);
    float broad = fbm(curl + world * .35 + seed);
    float fine = fbm(curl * 2.8 + world * .73 + vec2(7.1, seed * 1.7));
    float footprint = 1.0 - smoothstep(.64 + (broad - .5) * .12, 1.06,
        abs(p.x) + abs(p.y) * 1.72);
    float pressure_line = exp(-pow(outward
        - sin(across * 4.1 - elapsed * 6.0) * .055, 2.0) * 16.0)
        * (1.0 - smoothstep(.65, 1.08, abs(across))) * shell;
    float after_contact = step(.0001, contact);
    float dust_life = mix(smoothstep(.12, .58, descent), exp(-contact * 9.0), after_contact);
    float dust = smoothstep(.36, .73, broad * .72 + fine * .28)
        * footprint * dust_life;
    float floor_glow = exp(-pow(p.y + .02, 2.0) * 29.0)
        * (1.0 - smoothstep(.24, 1.02, abs(p.x))) * shell;
    float flash = exp(-contact * 16.0) * step(.0001, contact);
    float silver = smoothstep(.93, .997, fine) * footprint * (shell + flash);
    vec3 pressure_blue = mix(vec3(.32, .38, .48), vec3(.70, .80, .92), broad);
    vec3 dust_gray = vec3(.29, .31, .35);
    vec3 color = mix(pressure_blue, dust_gray, dust * .72 + dissipation * .32);
    color += mix(vec3(.82, .91, 1.04), tint, .12)
        * (floor_glow + pressure_line * .62) * (1.0 + flash * .48);
    color += vec3(.90, .96, 1.08) * silver;
    float visible = mix(formation * .035, 1.0, descent) * (1.0 - dissipation);
    float alpha = (dust * .36 + floor_glow * .16 + pressure_line * .34
        + silver * .12) * visible;
    COLOR = vec4(color, alpha * COLOR.a);
}
