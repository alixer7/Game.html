// Default clay vertex stage (wind sway for static meshes).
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
