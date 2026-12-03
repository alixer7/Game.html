shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled;
uniform float opacity = 0.5;
uniform float softness = 1.0;
void fragment() {
	float d = length(UV - vec2(0.5)) * 2.0;
	float a = (1.0 - smoothstep(0.25 * softness, 1.0, d)) * opacity;
	ALBEDO = vec3(0.0);
	ALPHA = a;
}
