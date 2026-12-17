shader_type spatial;
// Falling water sheet: UV.y runs down the fall; streaks scroll downward.
render_mode cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform vec3 water_color : source_color = vec3(0.45, 0.72, 0.78);
uniform vec3 foam_color : source_color = vec3(0.95, 0.98, 1.0);
uniform float speed = 0.9;

void fragment() {
	vec2 uv = UV;
	float s1 = texture(noise_tex, vec2(uv.x * 3.0, uv.y * 0.6 - TIME * speed)).r;
	float s2 = texture(noise_tex, vec2(uv.x * 7.0 + 0.3, uv.y * 1.2 - TIME * speed * 1.6)).g;
	float streak = smoothstep(0.35, 0.85, s1 * 0.6 + s2 * 0.6);
	float bottom = smoothstep(0.75, 1.0, uv.y);
	vec3 col = mix(water_color, foam_color, clamp(streak + bottom * 0.8, 0.0, 1.0));
	ALBEDO = col;
	ROUGHNESS = 0.2;
	SPECULAR = 0.5;
	EMISSION = col * 0.12;
}
