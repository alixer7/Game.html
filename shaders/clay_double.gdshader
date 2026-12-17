shader_type spatial;
// Double-sided clay (leaves, fabrics, thin shells).
render_mode world_vertex_coords, cull_disabled, diffuse_burley, specular_schlick_ggx;

#include "res://shaders/clay_common.gdshaderinc"
#include "res://shaders/clay_vertex.gdshaderinc"

void fragment() {
	vec3 alb;
	vec3 n = FRONT_FACING ? NORMAL : -NORMAL;
	float ao;
	float rough;
	float spec;
	vec3 em;
	clay_surface(alb, n, VERTEX, COLOR, ao, rough, spec, em, VIEW);
	ALBEDO = alb;
	NORMAL = n;
	AO = ao;
	AO_LIGHT_AFFECT = 0.5;
	ROUGHNESS = rough;
	SPECULAR = spec;
	EMISSION = em;
	BACKLIGHT = alb * 0.35;
}
