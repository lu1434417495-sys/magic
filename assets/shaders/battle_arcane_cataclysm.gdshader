shader_type canvas_item;
render_mode unshaded, blend_mix;

// Deterministic local-space arcane shading. Playback supplies all time and
// phase uniforms so pause, frame-step, replay and captures remain seekable.
uniform float elapsed = 0.0;
uniform float formation : hint_range(0.0, 1.0) = 0.0;
uniform float collapse_phase : hint_range(0.0, 1.0) = 0.0;
uniform float impact_phase : hint_range(0.0, 1.0) = 0.0;
uniform float dissipation : hint_range(0.0, 1.0) = 0.0;
uniform float seed = 0.0;
uniform float tile_scale = 96.0;
uniform vec3 tint : source_color = vec3(0.70, 0.26, 0.94);
uniform vec2 light_bias = vec2(1.0, 0.0);
uniform vec2 field_offset = vec2(0.0);
uniform float center_strength : hint_range(0.0, 1.0) = 0.0;
uniform bool focal_core = false;
uniform bool contact_applied = false;
varying vec2 local_position;

void vertex() {
    local_position = VERTEX;
}

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 34.57);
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
    float value = noise21(p) * 0.53;
    value += noise21(p * 2.03 + vec2(13.7, 5.1)) * 0.28;
    value += noise21(p * 4.11 + vec2(3.9, 21.7)) * 0.13;
    return value + noise21(p * 8.23 + 47.3) * 0.06;
}

vec4 folded_core(vec2 position, float authored_alpha) {
    vec2 p = position + vec2(0.0, 0.082);
    float split = smoothstep(0.0, 0.32, impact_phase) * 0.026;
    p.y -= sign(p.y) * split;
    float compression = 1.0 - smoothstep(0.58, 1.0, collapse_phase);
    float coarse = fbm(p * vec2(17.0, 11.0) + vec2(elapsed * -0.58, elapsed * 0.26));
    float detail = fbm(p * vec2(48.0, 30.0) + vec2(elapsed * 0.32, -elapsed * 0.73));
    float height = 1.0 - smoothstep(0.17, 0.25, abs(p.y));
    float throat = 0.026 + compression * 0.018;
    float fold_width = throat + abs(p.y) * (0.32 + compression * 0.26);
    float shell_distance = abs(p.x + (coarse - 0.5) * 0.018) / fold_width;
    float volume = (1.0 - smoothstep(0.68, 1.30, shell_distance)) * height;
    float rim = exp(-pow((shell_distance - 0.86) * 7.0, 2.0)) * height;
    float light = clamp((coarse - fbm(p * vec2(17.0, 11.0)
        + vec2(elapsed * -0.58 - 0.20, elapsed * 0.26 - 0.13))) * 4.0 + 0.35, 0.0, 1.0);
    float fissure = pow(clamp(1.0 - abs(detail - 0.58) * 17.0, 0.0, 1.0), 3.0) * volume;
    float spine = exp(-abs(p.x + sin(p.y * 42.0 + elapsed * 2.2) * 0.006) * 230.0) * height;

    // Thin curved refraction wakes move inward around the one upright core.
    vec2 projected = p * vec2(1.0, 2.0);
    float radius = length(projected);
    float angle = atan(projected.y, projected.x) + radius * 3.8 + elapsed * 0.8;
    float streams = pow(max(0.0, sin(angle * 6.0 + coarse * 2.6)), 17.0);
    streams *= smoothstep(0.08, 0.15, radius) * (1.0 - smoothstep(0.25, 0.38, radius));
    streams *= 0.14 + detail * 0.25;
    float contact = contact_applied ? exp(-impact_phase * 15.0) : 0.0;
    float fracture = exp(-abs(p.y) * 260.0) * exp(-abs(p.x) * 15.0) * contact;
    vec3 color = mix(vec3(0.025, 0.008, 0.08), vec3(0.40, 0.11, 0.70), light);
    color += vec3(0.55, 0.22, 0.96) * rim * (0.3 + detail * 0.6);
    color += vec3(1.0, 0.77, 0.37) * (fissure * 0.70 + spine * 0.75 + fracture * 0.90);
    color = mix(color, vec3(0.59, 0.28, 0.94), clamp(streams * 2.0, 0.0, 1.0));
    float alpha = max(volume * 0.88 + rim * 0.18, streams + fracture * 0.55);
    return vec4(color, clamp(alpha, 0.0, 0.94) * authored_alpha);
}

vec4 arcane_field(vec2 position, vec4 authored) {
    vec2 map_position = position;
    vec2 world_position = map_position + field_offset;
    vec2 direction = length(light_bias) > 0.001 ? normalize(light_bias) : vec2(1.0, 0.0);
    vec2 tangent = vec2(-direction.y, direction.x);
    vec2 arcane_space = vec2(dot(world_position, direction), dot(world_position, tangent));

    // All tile carriers sample the same inward-warped field. The visible
    // motion points toward the shared origin instead of blooming locally.
    vec2 inward_axis = length(world_position) > 0.001 ? normalize(-world_position) : -direction;
    vec2 advected_position = world_position + inward_axis * collapse_phase *
        (0.18 + length(world_position) * 0.12);
    vec2 flow = inward_axis * elapsed * 0.045 + vec2(elapsed * -0.018, elapsed * 0.012);
    arcane_space = vec2(dot(advected_position, direction), dot(advected_position, tangent));
    float radius = length(arcane_space * vec2(1.0, 1.7));
    float angle = atan(arcane_space.y * 1.7, arcane_space.x) + radius * 0.54 - elapsed * 0.48;
    vec2 swirl = vec2(cos(angle), sin(angle)) * radius;
    float coarse = fbm(swirl * vec2(2.7, 4.2) + flow);
    float detail = noise21(swirl * vec2(14.0, 19.0) - flow * 2.1);
    float fold = smoothstep(0.34, 0.78, coarse) * (0.55 + detail * 0.45);

    // A local gold-white source travels inward during collapse. The opposite
    // side stays deep violet, creating readable projected light and shadow.
    vec2 light_origin = -direction * mix(0.28, 0.02, collapse_phase) + vec2(0.0, -0.06);
    float light_distance = length((world_position - light_origin) * vec2(1.0, 1.65));
    float local_light = exp(-light_distance * 3.6);
    local_light *= mix(0.28, 1.0, formation) * (0.68 + collapse_phase * 0.32)
        * (0.58 + center_strength * 0.62);
    float underside = 1.0 - smoothstep(-0.30, 0.38, map_position.y);

    float authored_luma = dot(authored.rgb, vec3(0.299, 0.587, 0.114));
    float cloud_mask = 1.0 - smoothstep(0.28, 0.64, authored_luma);
    float filament_mask = smoothstep(0.42, 0.88, authored_luma);
    vec3 violet_shadow = vec3(0.055, 0.008, 0.105);
    vec3 violet_body = mix(vec3(0.16, 0.025, 0.30), tint * vec3(0.42, 0.30, 0.62), fold);
    vec3 shaded_cloud = mix(violet_shadow, violet_body, 0.34 + local_light * 0.58 + underside * 0.10);
    shaded_cloud *= mix(0.70, 1.05, detail);

    float fracture_field = fbm(arcane_space * vec2(5.8, 8.6) + seed * 0.35);
    fracture_field += arcane_space.x * 0.91 + arcane_space.y * 0.47;
    float fracture = 1.0 - smoothstep(0.014, 0.050,
        abs(fract(fracture_field * 2.55) - 0.5));
    fracture *= smoothstep(0.02, 0.26, impact_phase) * (1.0 - impact_phase * 0.82)
        * (0.18 + center_strength * 0.32);

    vec3 color = mix(authored.rgb, shaded_cloud, cloud_mask * 0.84);
    vec3 filament = mix(tint * 1.18, vec3(1.0, 0.89, 0.55), local_light * 0.74 + fracture * 0.46);
    color = mix(color, filament, filament_mask * (0.30 + local_light * 0.48));
    color += vec3(1.0, 0.79, 0.34) * fracture * (0.16 + local_light * 0.32);

    // The short contact pulse lifts nearby values without flattening the map
    // into a white flash; authored alpha and fade still own visibility.
    float contact_glow = exp(-impact_phase * 13.0) * local_light;
    color += vec3(0.70, 0.35, 1.0) * contact_glow * 0.075;
    float cloud_density = smoothstep(0.22, 0.68, coarse) * (0.58 + detail * 0.42);
    float field_mask = 1.0 - smoothstep(0.025, 0.055, authored.r);
    float footprint = abs(map_position.x) / 0.56 + abs(map_position.y) / 0.28;
    float carrier_edge = 1.0 - smoothstep(0.68, 0.96, footprint);
    float luminous_fold = smoothstep(0.53, 0.68, coarse) * cloud_density;
    color += mix(vec3(0.22, 0.065, 0.45), vec3(0.98, 0.65, 0.27), local_light)
        * luminous_fold * field_mask;
    float compression_window = mix(0.76, 1.0, smoothstep(0.12, 0.78, collapse_phase));
    float opacity = authored.a * mix(1.0, 0.10 + cloud_density * 0.48, cloud_mask)
        * mix(1.0, carrier_edge, field_mask) * compression_window
        * (1.0 - dissipation * 0.82);
    return vec4(color, opacity);
}

void fragment() {
    vec2 position = local_position / max(tile_scale, 1.0);
    COLOR = focal_core ? folded_core(position, COLOR.a) : arcane_field(position, COLOR);
}
