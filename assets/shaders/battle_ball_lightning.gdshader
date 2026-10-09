shader_type canvas_item;
render_mode unshaded;

uniform float effect_mode = 0.0;
uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float travel : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float contact_flash : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec2 map_origin = vec2(0.0);
uniform vec2 flow_bias = vec2(1.0, 0.0);
uniform vec4 carrier_rect = vec4(-1.0, -1.0, 2.0, 2.0);
uniform vec3 tint : source_color = vec3(0.47, 0.79, 1.0);
varying vec2 plasma_uv;
varying vec2 map_position;

void vertex() {
    plasma_uv = (VERTEX - carrier_rect.xy) / max(carrier_rect.zw, vec2(0.001));
    map_position = (map_origin + VERTEX) / max(tile_scale, 1.0);
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32 + seed * .017);
    return fract(p.x * p.y);
}

float noise21(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1.0, 0.0)), f.x),
        mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0)), f.x), f.y);
}

float fbm(vec2 p) {
    float n = noise21(p) * .54;
    p = p * 2.07 + vec2(13.7, 5.1);
    n += noise21(p) * .29;
    p = p * 2.13 + vec2(2.4, 17.9);
    return n + noise21(p) * .17;
}

vec4 projectile_color() {
    vec2 p = (plasma_uv - .5) * 2.0;
    vec2 spin = vec2(elapsed * 1.55, -elapsed * 1.17);
    float broad = fbm(p * 2.15 + spin + seed * .031);
    float fine = fbm(p * 7.4 - spin * 1.73 + vec2(seed * .071, 11.3));
    vec2 warp = vec2(
        fbm(p * 3.2 + spin.yx + 4.8),
        fbm(p * 3.2 - spin.xy + 9.1)) - .5;
    float breathing = 1.0 + sin(elapsed * 10.7 + broad * 5.2 + seed) * .035;
    vec2 organic = p * vec2(.94 + fine * .08, 1.04 - broad * .07) / breathing
        + warp * .22;
    float radius = length(organic);
    float body = 1.0 - smoothstep(.76 + (broad - .5) * .10,
        .98 + (fine - .5) * .035, radius);
    float z = sqrt(max(0.0, 1.0 - min(radius * radius, 1.0)));
    vec3 normal = normalize(vec3(organic, z));
    vec3 light_dir = normalize(vec3(-.48, -.62, .78));
    float light = .20 + max(0.0, dot(normal, light_dir)) * .88;
    float shadow = smoothstep(-.18, .72, dot(normal, light_dir));
    float rim = pow(1.0 - z, 2.4);
    float ridge = 1.0 - abs(fine * 2.0 - 1.0);
    float cracks = smoothstep(.86, .985, ridge + broad * .18) * body;
    float hot_fold = smoothstep(.64, .92, broad * .54 + fine * .46) * body;
    float pulse = .88 + sin(elapsed * 15.0 + seed) * .09;
    vec3 deep = vec3(.035, .012, .18);
    vec3 cyan = mix(vec3(.025, .54, 1.08), tint, .38);
    vec3 color = mix(deep, cyan, shadow * .72 + broad * .20);
    color *= light;
    color += vec3(.38, .92, 1.28) * hot_fold * .72;
    color += vec3(.91, 1.19, 1.34) * cracks * (1.05 + contact_flash);
    color += vec3(.72, .17, .92) * rim * .74;
    float halo = (1.0 - smoothstep(.82, 1.16, radius)) - body * .58;
    color += vec3(.60, .12, .86) * halo * .56;
    float formed = smoothstep(0.0, .18, formation + travel);
    float rupture = smoothstep(.08, .94, contact);
    float torn = smoothstep(.90, .995,
        sin(atan(organic.y, organic.x) * 7.0 + fine * 8.0 + seed) * .5 + .5)
        * rupture * body;
    color += vec3(.88, 1.20, 1.36) * torn * (1.0 + contact_flash);
    float alpha = (body * .96 + halo * .42) * formed
        * (1.0 - dissipation) * pulse * (1.0 - rupture * .82);
    alpha *= 1.0 - torn * .72;
    return vec4(color, alpha);
}

vec4 ground_color() {
    vec2 p = (plasma_uv - vec2(.5, .69)) * vec2(2.0, 3.15);
    vec2 dir = length(flow_bias) > .001 ? normalize(flow_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-dir.y, dir.x);
    vec2 world = map_position;
    vec2 curl = vec2(dot(p, tangent) * 2.2 + elapsed * 1.18,
        dot(p, dir) * 1.34 - elapsed * .83 + sin(elapsed * 2.7 + seed) * .15);
    float broad = fbm(curl + world * .34 + seed * .027);
    float fine = fbm(curl * 2.85 + world * .71 + vec2(7.1, seed * .043));
    float broken = 1.0 - smoothstep(.42 + (broad - .5) * .26, .91,
        length(p * vec2(.73, 1.30)));
    float cloud = smoothstep(.34, .73, broad * .66 + fine * .34) * broken;
    float ground = exp(-pow(p.y - .42, 2.0) * 22.0)
        * (1.0 - smoothstep(.06, 1.10, abs(p.x)));
    float fissure = smoothstep(.91, .992, 1.0 - abs(fine * 2.0 - 1.0))
        * broken;
    float flash = contact_flash;
    vec3 shadow = vec3(.035, .012, .16);
    vec3 cyan = mix(vec3(.018, .44, 1.02), tint, .32);
    vec3 color = mix(shadow, cyan, broad * .68 + ground * .24);
    color += vec3(.72, 1.12, 1.31) * fissure * (contact + flash);
    color += mix(vec3(.11, .58, 1.13), vec3(.72, .16, .88), broad)
        * ground * (.46 + flash * .92);
    float visible = mix(formation * .06, 1.0, travel) * (1.0 - dissipation);
    float alpha = (cloud * .43 + ground * .22 + fissure * .31)
        * visible;
    return vec4(color, alpha);
}

void fragment() {
    vec4 result;
    if (effect_mode > .5) {
        result = projectile_color();
    } else {
        result = ground_color();
    }
    COLOR = vec4(result.rgb, result.a * COLOR.a);
}
