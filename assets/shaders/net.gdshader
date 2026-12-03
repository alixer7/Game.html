// Goal net: procedural knotted mesh pattern with alpha; vertices bulge when the ball hits.
shader_type spatial;
render_mode cull_disabled, diffuse_burley, depth_draw_opaque;

uniform vec3 net_col : source_color = vec3(0.95);
uniform float cell = 0.12;
uniform float thread = 0.012;
uniform vec3 impact_pos = vec3(0.0, -100.0, 0.0);
uniform float impact_amount = 0.0;
uniform vec3 impact_dir = vec3(1.0, 0.0, 0.0);

varying vec3 wpos;

void vertex() {
	vec3 w = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float d = length(w - impact_pos);
	float bulge = impact_amount * exp(-d * d * 1.8);
	w += impact_dir * bulge;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(w, 1.0)).xyz;
	wpos = w;
}

void fragment() {
	// hexagon-ish diamond mesh using UV in metres
	vec2 uv = UV / cell;
	vec2 g = abs(fract(uv + vec2(0.5)) - 0.5);
	vec2 g2 = abs(fract(vec2(uv.x + uv.y, uv.x - uv.y) * 0.7071 + 0.5) - 0.5);
	float t = thread / cell;
	vec2 fw = fwidth(uv) * 0.9;
	float a1 = 1.0 - smoothstep(t - fw.x, t + fw.x, min(g2.x, g2.y));
	float a = a1;
	// keep threads visible at distance (coverage instead of aliasing)
	float cov = clamp(t * 4.0 / max(fw.x * 2.0, 1e-4), 0.0, 1.0);
	a = mix(clamp(t * 4.5, 0.0, 1.0), a, cov);
	if (a < 0.08) {
		discard;
	}
	ALBEDO = net_col;
	ALPHA = clamp(a * 1.2, 0.0, 1.0);
	ALPHA_SCISSOR_THRESHOLD = 0.3;
	ROUGHNESS = 0.9;
}
