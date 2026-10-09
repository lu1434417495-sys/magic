shader_type canvas_item;
render_mode unshaded;
uniform float elapsed = 0.0;
uniform float growth : hint_range(0.0, 1.0) = 0.0;
uniform float contact : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec3 tint : source_color = vec3(.92, .48, .10);
varying vec2 local_position;
void vertex() { local_position = VERTEX / max(1.0, tile_scale); }
float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 31.17 + seed * 37.0);
    return fract(p.x * p.y);
}
float noise21(vec2 p) {
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash21(i), hash21(i + vec2(1,0)), f.x),
        mix(hash21(i + vec2(0,1)), hash21(i + vec2(1)), f.x), f.y);
}
float segment(vec2 p, vec2 a, vec2 b) {
    vec2 delta = b - a;
    return length(p - a - delta * clamp(dot(p-a, delta) / max(dot(delta,delta), .0001), 0.0, 1.0));
}
float glyph(vec2 p, float variant) {
    float d = segment(p, vec2(0,-.14), vec2(0,.14));
    d = min(d, segment(p, vec2(0,-.13), vec2(.085,-.045)));
    d = min(d, segment(p, vec2(.085,-.045), vec2(0,.025)));
    d = min(d, segment(p, vec2(0,-.025), vec2(-.065,.04)));
    d = min(d, segment(p, vec2(-.065,.04), vec2(0,.10)));
    if (variant > .45) d = min(d, segment(p, vec2(-.065,-.11), vec2(.06,.10)));
    return d;
}
void fragment() {
    vec2 p = local_position;
    float collapse = smoothstep(.13, .82, contact);
    float ink = 0.0, aura = 0.0, etch = 0.0;
    for (int i = 0; i < 3; i++) {
        float index = float(i);
        float variant = hash21(vec2(index+1.0,seed*31.0));
        vec2 center = vec2((index-1.0)*.23, -.21 - variant*.18 - sin(growth*3.14159)*.10);
        center.x *= 1.0 - collapse*.65;
        center.y -= collapse*.11;
        vec2 q = (p-center) / (.66 + variant*.28);
        q.x += q.y * (variant-.5)*.48;
        float d = glyph(q, variant);
        float write_phase = smoothstep(.10+index*.06, .68+index*.06, growth);
        float reveal = smoothstep(q.y-.18, q.y+.12, write_phase*.40-.18);
        float grain = noise21(q*57.0+seed*13.0);
        ink += (1.0-smoothstep(.006,.025,d)) * reveal * (.73+grain*.27);
        aura += exp(-d*29.0) * reveal;
        etch += exp(-d*140.0) * reveal * smoothstep(.38,.88,grain);
    }
    vec2 ground = vec2(p.x, (p.y+.015)*2.7);
    float angle = atan(ground.y,ground.x);
    float r = length(ground);
    float broken = smoothstep(-.45,.10,sin(angle*3.0+seed*17.0+elapsed*.42));
    float arc = exp(-abs(r-(.33-collapse*.15))*150.0)*broken;
    float inner = exp(-abs(r-.21)*190.0)*smoothstep(.30,.60,sin(angle*5.0-seed*11.0));
    ink += arc*.60+inner*.34;
    aura += exp(-abs(r-.33)*37.0)*broken*.24;
    float flicker = .88 + .12*sin(elapsed*7.0+seed*23.0);
    vec3 color = mix(vec3(.36,.11,.018),vec3(.96,.53,.075),clamp(ink,0.0,1.0));
    color = mix(color,vec3(1.0,.86,.47),clamp(etch*.65,0.0,.80));
    color += vec3(.24,.10,.009)*aura*.18;
    float alpha = clamp(ink*.94+aura*.18,0.0,.97)*flicker;
    vec2 edge = smoothstep(vec2(0.0),vec2(.10),UV)
        *smoothstep(vec2(0.0),vec2(.10),vec2(1.0)-UV);
    float fade = smoothstep(.02,.30,growth)*(1.0-smoothstep(.20,1.0,dissipation));
    COLOR = vec4(color,alpha*fade*edge.x*edge.y*COLOR.a);
}
