shader_type spatial;
// Whole-world low-resolution terrain. Sinks out of sight inside the radius where
// streamed full-resolution chunks are present (centre = player_world_pos).
render_mode world_vertex_coords, cull_back, diffuse_burley, specular_schlick_ggx;

#include "res://shaders/clay_common.gdshaderinc"

global uniform vec3 player_world_pos;
uniform float sink_radius = 200.0;

void vertex() {
	v_tex_pos = VERTEX;
	v_mat = vec2(0.0);
	float d = length(VERTEX.xz - player_world_pos.xz);
	VERTEX.y -= (1.0 - smoothstep(sink_radius - 12.0, sink_radius, d)) * 40.0;
}

void fragment() {
	vec3 alb;
	vec3 n = NORMAL;
	float ao;
	float rough;
	float spec;
	vec3 em;
	clay_surface(alb, n, VERTEX, COLOR, ao, rough, spec, em, VIEW);
	ALBEDO = alb;
	NORMAL = n;
	AO = ao;
	ROUGHNESS = rough;
	SPECULAR = spec;
	EMISSION = em;
}
