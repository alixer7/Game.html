// Football: truncated-icosahedron panels (12 pentagons, 20 hexagons) computed from the
// object-space normal, with stitched seams and a modern two-colour print.
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec3 hex_col : source_color = vec3(0.96, 0.96, 0.95);
uniform vec3 pent_col : source_color = vec3(0.08, 0.12, 0.30);
uniform vec3 accent_col : source_color = vec3(0.95, 0.70, 0.10);
uniform vec3 seam_col : source_color = vec3(0.35, 0.35, 0.36);

varying vec3 onorm;

void vertex() {
	onorm = normalize(VERTEX);
}

const float PHI = 1.6180339887;
const float D_RATIO = 1.02653; // pentagon / hexagon face distance

void fragment() {
	vec3 n = normalize(onorm);
	// pentagon centres: icosahedron vertices
	vec3 P[12] = vec3[](
		vec3(0.0, 1.0, PHI), vec3(0.0, -1.0, PHI), vec3(0.0, 1.0, -PHI), vec3(0.0, -1.0, -PHI),
		vec3(1.0, PHI, 0.0), vec3(-1.0, PHI, 0.0), vec3(1.0, -PHI, 0.0), vec3(-1.0, -PHI, 0.0),
		vec3(PHI, 0.0, 1.0), vec3(-PHI, 0.0, 1.0), vec3(PHI, 0.0, -1.0), vec3(-PHI, 0.0, -1.0));
	float ip = 1.0 / PHI;
	// hexagon centres: dodecahedron vertices
	vec3 H[20] = vec3[](
		vec3(1.0, 1.0, 1.0), vec3(1.0, 1.0, -1.0), vec3(1.0, -1.0, 1.0), vec3(1.0, -1.0, -1.0),
		vec3(-1.0, 1.0, 1.0), vec3(-1.0, 1.0, -1.0), vec3(-1.0, -1.0, 1.0), vec3(-1.0, -1.0, -1.0),
		vec3(0.0, ip, PHI), vec3(0.0, -ip, PHI), vec3(0.0, ip, -PHI), vec3(0.0, -ip, -PHI),
		vec3(ip, PHI, 0.0), vec3(-ip, PHI, 0.0), vec3(ip, -PHI, 0.0), vec3(-ip, -PHI, 0.0),
		vec3(PHI, 0.0, ip), vec3(-PHI, 0.0, ip), vec3(PHI, 0.0, -ip), vec3(-PHI, 0.0, -ip));
	float best = -1.0;
	float second = -1.0;
	bool best_is_pent = false;
	float pent_dot = -1.0;
	for (int i = 0; i < 12; i++) {
		float s = dot(n, normalize(P[i])) / D_RATIO;
		pent_dot = max(pent_dot, dot(n, normalize(P[i])));
		if (s > best) { second = best; best = s; best_is_pent = true; }
		else if (s > second) { second = s; }
	}
	for (int i = 0; i < 20; i++) {
		float s = dot(n, normalize(H[i]));
		if (s > best) { second = best; best = s; best_is_pent = false; }
		else if (s > second) { second = s; }
	}
	float gap = best - second;
	float fw = fwidth(gap) * 1.2 + 1e-5;
	float seam = 1.0 - smoothstep(0.004, 0.004 + fw + 0.004, gap);
	vec3 col = best_is_pent ? pent_col : hex_col;
	// accent ring around each pentagon (printed on the neighbouring hexagons)
	float ring = smoothstep(0.935, 0.94, pent_dot) - smoothstep(0.955, 0.96, pent_dot);
	if (!best_is_pent) {
		col = mix(col, accent_col, ring);
	}
	col = mix(col, seam_col, seam * 0.85);
	ALBEDO = col;
	ROUGHNESS = mix(0.32, 0.7, seam);
	SPECULAR = 0.55;
	CLEARCOAT = 0.4;
	CLEARCOAT_ROUGHNESS = 0.25;
}
