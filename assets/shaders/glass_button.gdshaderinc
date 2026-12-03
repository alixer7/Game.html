// Frosted-glass disc shared by glass_button.gdshader (blurs the pitch behind it)
// and glass_button_flat.gdshader (low graphics quality: plain tinted glass, no
// screen copy). Each disc is drawn as a square EXTENT times its radius (room for
// the drop shadow and the halo); its data rides in the vertex colour:
//   r = pressed 0..1   g = mode 0 attack .. 1 defence   b = glow (charge) 0..1   a = opacity

uniform vec3 accent_attack = vec3(1.0, 0.76, 0.22);
uniform vec3 accent_defence = vec3(0.30, 0.78, 1.0);

const float EXTENT = 1.3;

// q: position in disc radii (edge at |q| = 1), aa: edge softness in radii,
// bg: what is seen through the glass, body: opacity of the glass body
vec4 glass_disc(vec4 data, vec2 q, float aa, vec3 bg, float body) {
	float pressed = data.r;
	float mode = data.g;
	float glow = data.b;
	float r = length(q);
	float disc = 1.0 - smoothstep(1.0 - aa, 1.0, r);
	vec3 accent = mix(accent_attack, accent_defence, mode);

	// frosted body: the background desaturated, darkened and tinted
	float lum = dot(bg, vec3(0.299, 0.587, 0.114));
	vec3 col = mix(bg, vec3(lum), 0.45) * 0.48 + vec3(0.07, 0.09, 0.12);
	col = mix(col, accent * 0.6, 0.07 + 0.24 * pressed + 0.14 * glow);

	// curved sheen over the top half, soft shade towards the rim
	float sheen = (1.0 - smoothstep(-0.38, 0.72, q.y + 0.28 * q.x * q.x)) * (1.0 - smoothstep(0.6, 0.97, r));
	col += vec3(0.15) * sheen * (1.0 - 0.5 * pressed);
	col -= vec3(0.05) * smoothstep(0.55, 1.0, r);
	// a little light gathered at the bottom edge (refraction)
	col += accent * 0.12 * smoothstep(0.55, 0.95, r) * smoothstep(0.2, 0.9, q.y);

	// bevelled rim, lit from the top-left
	vec2 n = q / max(r, 1e-4);
	float lit = clamp(0.5 - 0.5 * dot(n, normalize(vec2(0.55, 0.85))), 0.0, 1.0);
	float rim = smoothstep(0.86, 0.975, r) * disc;
	col += rim * mix(vec3(0.04), vec3(0.8), lit * lit) * 0.6;
	col += rim * accent * (0.12 + 0.3 * pressed + 0.45 * glow);

	// drop shadow, and an accent halo while pressed / charging
	float sh = (1.0 - smoothstep(0.92, 1.27, length(q - vec2(0.0, 0.08)))) * (1.0 - disc) * 0.36;
	float halo = (1.0 - smoothstep(1.0, 1.27, r)) * (1.0 - disc) * max(pressed * 0.5, glow * 0.75);

	vec4 outc = vec4(0.0, 0.0, 0.0, sh);
	outc = mix(outc, vec4(accent, 1.0), halo);
	float body_a = mix(body, 1.0, 0.25 * pressed);
	body_a = max(body_a, rim * 0.9);
	outc = mix(outc, vec4(col, body_a), disc);
	outc.a *= data.a;
	return outc;
}
