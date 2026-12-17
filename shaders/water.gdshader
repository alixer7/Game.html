shader_type spatial;
// Stylised clay-world water: opaque (cheap on mobile), glossy, two scrolling
// normal layers, fresnel tint from deep to sky colour, gentle vertex swell.
// COLOR.rgb = shallow tint (baked per vertex), COLOR.a = 1 deep .. 0 shore.
// UV = flow direction * speed (canal / river); zero for still water.
render_mode world_vertex_coords, cull_back, diffuse_burley, specular_schlick_ggx;

global uniform float clay_ambient;
global uniform vec2 wind_dir;
global uniform float wind_strength;

uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap, repeat_enable;
uniform vec3 deep_color : source_color = vec3(0.06, 0.28, 0.36);
uniform vec3 shallow_color : source_color = vec3(0.22, 0.6, 0.6);
uniform vec3 foam_color : source_color = vec3(0.92, 0.95, 0.93);
uniform float swell = 0.0;          // vertex wave height (sea)
uniform float tiling = 0.06;
uniform float normal_depth = 0.55;
uniform float roughness_v = 0.06;
uniform float shore_foam = 0.0;

varying vec2 v_flow;
varying float v_depth;
varying vec3 v_tint;

void vertex() {
	v_flow = UV;
	v_depth = COLOR.a;
	v_tint = COLOR.rgb;
	if (swell > 0.0) {
		vec2 p = VERTEX.xz;
		float w = sin(dot(p, vec2(0.06, 0.08)) + TIME * 0.9) * 0.6 + sin(dot(p, vec2(-0.11, 0.05)) + TIME * 1.3) * 0.4;
		VERTEX.y += w * swell * (0.3 + 0.7 * COLOR.a);
	}
}

void fragment() {
	vec3 wp = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec2 p = wp.xz * tiling;
	vec2 flow = v_flow;
	float t = TIME;
	vec2 drift = wind_dir * 0.012 * (0.5 + wind_strength);
	vec3 n1 = texture(normal_tex, p + flow * t * 0.12 + drift * t).rgb;
	vec3 n2 = texture(normal_tex, p * 1.9 - flow.yx * t * 0.05 - drift * t * 0.7 + vec2(0.37, 0.71)).rgb;
	NORMAL_MAP = normalize(mix(n1, n2, 0.5));
	NORMAL_MAP_DEPTH = normal_depth;
	float ndv = clamp(dot(NORMAL, VIEW), 0.0, 1.0);
	float fres = pow(1.0 - ndv, 4.0);
	vec3 base = mix(shallow_color * v_tint * 1.6, deep_color, smoothstep(0.0, 1.0, v_depth));
	// moving foam streaks in flowing water and along shores
	float streak = texture(normal_tex, p * 0.6 + flow * t * 0.35).b;
	float foam = smoothstep(0.82, 0.96, streak) * clamp(length(flow) * 0.8, 0.0, 1.0);
	foam = max(foam, shore_foam * (1.0 - smoothstep(0.0, 0.22, v_depth)) * (0.6 + 0.4 * sin(t * 1.5 + wp.x * 0.3 + wp.z * 0.2)));
	ALBEDO = mix(base, foam_color, foam * 0.8);
	ROUGHNESS = mix(roughness_v, 0.5, foam);
	SPECULAR = 0.6;
	METALLIC = 0.0;
	EMISSION = mix(base, vec3(0.6, 0.75, 0.85), 0.5) * fres * 0.25 * clay_ambient;
}
