shader_type spatial;
render_mode world_vertex_coords, cull_back, diffuse_burley, specular_schlick_ggx;

#include "res://shaders/clay_common.gdshaderinc"
#include "res://shaders/clay_vertex.gdshaderinc"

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
	AO_LIGHT_AFFECT = 0.55;
	ROUGHNESS = rough;
	SPECULAR = spec;
	EMISSION = em;
}
