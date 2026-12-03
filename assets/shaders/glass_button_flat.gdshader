shader_type canvas_item;
// Low graphics quality version of glass_button.gdshader: tinted translucent glass
// without the copy of the screen behind it.

#include "res://assets/shaders/glass_button.gdshaderinc"

void fragment() {
	vec2 q = (UV * 2.0 - 1.0) * EXTENT;
	float aa = max(fwidth(length(q)) * 1.25, 0.004);
	COLOR = glass_disc(COLOR, q, aa, vec3(0.22, 0.27, 0.32), 0.58);
}
