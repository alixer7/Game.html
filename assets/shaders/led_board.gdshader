shader_type spatial;
// Pitch-side LED advertising boards. Each panel shows a different fictional
// sponsor from the ad atlas (text rendered at start-up) over animated colour
// fields, and switches to the next sponsor every few seconds.
render_mode unshaded, cull_back;

uniform sampler2D atlas : source_color, filter_linear_mipmap;
uniform int ad_count = 6;
uniform float panel_len = 12.0;     // metres per panel (u is in metres)
uniform float board_h = 0.95;
uniform float brightness = 1.4;

const vec3 BG[6] = vec3[](vec3(0.05, 0.25, 0.75), vec3(0.85, 0.08, 0.1), vec3(0.02, 0.02, 0.04),
	vec3(0.95, 0.7, 0.05), vec3(0.05, 0.55, 0.25), vec3(0.45, 0.1, 0.65));

void fragment() {
	float u = UV.x;
	float panel = floor(u / panel_len);
	float local = fract(u / panel_len);
	float cycle = floor(TIME / 7.0);
	int idx = int(mod(panel + cycle * 2.0, float(ad_count)));
	vec3 bg = BG[idx];
	// subtle moving gradient band
	float band = 0.5 + 0.5 * sin((local * 6.2831) - TIME * 1.5 + panel);
	vec3 col = bg * (0.75 + 0.25 * band);
	// sponsor text from the atlas (one row per sponsor)
	vec2 auv = vec2(local, (UV.y + float(idx)) / float(ad_count));
	vec4 txt = texture(atlas, auv);
	col = mix(col, vec3(1.0), txt.a * txt.r);
	// LED grid
	vec2 g = fract(vec2(u * 40.0, UV.y * board_h * 40.0));
	float led = smoothstep(0.0, 0.25, g.x) * smoothstep(1.0, 0.75, g.x) * smoothstep(0.0, 0.25, g.y) * smoothstep(1.0, 0.75, g.y);
	ALBEDO = col * brightness * (0.75 + 0.25 * led);
}
