shader_type canvas_item;
// Frosted glass for the on-screen buttons and the analog stick: the pitch behind
// each disc shows through blurred (see glass_button.gdshaderinc for the data).

#include "res://assets/shaders/glass_button.gdshaderinc"

uniform sampler2D screen_tex : hint_screen_texture, repeat_disable, filter_linear_mipmap;
uniform float blur_lod = 3.2;

void fragment() {
	vec2 q = (UV * 2.0 - 1.0) * EXTENT;
	float aa = max(fwidth(length(q)) * 1.25, 0.004);
	vec3 bg = textureLod(screen_tex, SCREEN_UV, blur_lod).rgb;
	COLOR = glass_disc(COLOR, q, aa, bg, 0.93);
}
