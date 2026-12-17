// Soft clay material shared code.
// Vertex data layout produced by ClayMesh:
//   COLOR.rgb = albedo, COLOR.a = baked AO
//   static : UV = (gloss, glow)     UV2 = (sway, unused)
//   skinned: UV = (rest.x, rest.y)  UV2 = (rest.z, gloss)

global uniform float clay_ambient;
global uniform float clay_night;
global uniform vec2 wind_dir;
global uniform float wind_strength;

uniform sampler3D clay_noise : filter_linear_mipmap, repeat_enable;
uniform vec4 tint : source_color = vec4(1.0);
uniform float bump_fine = 0.0022;
uniform float bump_coarse = 0.010;
uniform float fine_scale = 2.6;
uniform float coarse_scale = 0.34;
uniform float macro_var = 0.09;
uniform float base_roughness = 0.74;
uniform float base_specular = 0.32;
uniform float rim_amount = 0.16;
uniform vec3 glow_color : source_color = vec3(1.0, 0.66, 0.32);
uniform float glow_energy = 3.2;
uniform bool skinned_rest = false;
uniform float detail_fade = 38.0;
uniform float sway_scale = 1.0;
uniform float wrap_soft = 0.35;

varying vec3 v_tex_pos;
varying vec2 v_mat;

void vertex() {
	// render_mode world_vertex_coords: VERTEX / NORMAL are in world space here.
	if (skinned_rest) {
		v_tex_pos = vec3(UV.x, UV.y, UV2.x);
		v_mat = vec2(UV2.y, 0.0);
	} else {
		v_tex_pos = VERTEX;
		v_mat = UV;
		float sway = UV2.x * sway_scale;
		if (sway > 0.0) {
			float ph = dot(VERTEX.xz, vec2(0.11, 0.17));
			float gust = 0.55 + 0.45 * sin(TIME * 0.9 + ph * 0.7);
			vec2 w = wind_dir * (wind_strength * gust * 0.10);
			w += vec2(sin(TIME * 2.1 + ph * 3.0), cos(TIME * 1.7 + ph * 2.3)) * (0.025 + 0.04 * wind_strength);
			VERTEX += vec3(w.x, -0.15 * length(w), w.y) * sway;
		}
	}
}

vec3 clay_bump(vec3 n, vec3 vpos, float h) {
	vec3 dpdx = dFdx(vpos);
	vec3 dpdy = dFdy(vpos);
	float dhdx = dFdx(h);
	float dhdy = dFdy(h);
	vec3 r1 = cross(dpdy, n);
	vec3 r2 = cross(n, dpdx);
	float det = dot(dpdx, r1);
	vec3 grad = sign(det) * (dhdx * r1 + dhdy * r2);
	return normalize(abs(det) * n - grad);
}

void clay_surface(inout vec3 albedo, inout vec3 normal, vec3 vpos, vec4 vcol, out float ao, out float rough, out float spec, out vec3 emission, vec3 view) {
	vec3 p = v_tex_pos;
	float dist = length(vpos);
	// Anti-aliasing: the 3D noise has no mipmaps, so fade each octave out once a
	// texel becomes smaller than ~a pixel (prevents moire on grazing surfaces).
	float fw = length(fwidth(p));
	float aa_f = clamp(1.6 - fw * fine_scale * 64.0, 0.0, 1.0);
	float aa_c = clamp(1.6 - fw * coarse_scale * 64.0, 0.0, 1.0);
	float fade = clamp(1.0 - dist / detail_fade, 0.0, 1.0) * aa_f;
	float hc = mix(0.5, texture(clay_noise, p * coarse_scale).r, aa_c);
	float hf = 0.5;
	if (fade > 0.0) {
		hf = texture(clay_noise, p * fine_scale + vec3(0.37, 0.11, 0.73)).r;
	}
	albedo = vcol.rgb * tint.rgb;
	albedo *= 1.0 + (hc - 0.5) * macro_var * 2.0;
	float cfade = clamp(1.0 - dist / (detail_fade * 2.5), 0.0, 1.0) * aa_c;
	float h = hc * bump_coarse * cfade + hf * bump_fine * fade;
	normal = clay_bump(normal, vpos, h);
	ao = vcol.a;
	float gloss = v_mat.x;
	rough = mix(base_roughness, 0.24, gloss);
	spec = mix(base_specular, 0.62, gloss);
	float ndv = clamp(dot(normal, view), 0.0, 1.0);
	float fres = pow(1.0 - ndv, 3.0);
	emission = albedo * fres * rim_amount * clay_ambient;
	emission += glow_color * (v_mat.y * clay_night * glow_energy);
}
