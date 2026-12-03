// Procedural football pitch: mowing stripes, grass variation and anti-aliased markings
// computed from world coordinates (crisp at any distance / resolution).
shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec3 grass_a : source_color = vec3(0.180, 0.392, 0.118);
uniform vec3 grass_b : source_color = vec3(0.224, 0.455, 0.141);
uniform vec3 grass_dry : source_color = vec3(0.36, 0.40, 0.18);
uniform vec3 line_col : source_color = vec3(0.92, 0.94, 0.92);
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform sampler2D noise_nrm : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform float stripe_width = 5.25;
uniform float half_length = 52.5;
uniform float half_width = 34.0;
uniform float line_w = 0.12;
uniform float wear = 0.35;

varying vec3 wpos;

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

float seg_dist(vec2 p, vec2 a, vec2 b) {
	vec2 pa = p - a;
	vec2 ba = b - a;
	float h = clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0);
	return length(pa - ba * h);
}

float markings(vec2 p) {
	float L = half_length;
	float W = half_width;
	float d = 1e5;
	// boundary
	d = min(d, seg_dist(p, vec2(-L, -W), vec2(L, -W)));
	d = min(d, seg_dist(p, vec2(-L, W), vec2(L, W)));
	d = min(d, seg_dist(p, vec2(-L, -W), vec2(-L, W)));
	d = min(d, seg_dist(p, vec2(L, -W), vec2(L, W)));
	// halfway line, centre circle and spot
	d = min(d, seg_dist(p, vec2(0.0, -W), vec2(0.0, W)));
	d = min(d, abs(length(p) - 9.15));
	d = min(d, max(length(p) - 0.11, 0.0));
	// both ends (mirror x)
	vec2 q = vec2(abs(p.x), p.y);
	float pa_x = L - 16.5;
	float ga_x = L - 5.5;
	d = min(d, seg_dist(q, vec2(pa_x, -20.16), vec2(pa_x, 20.16)));
	d = min(d, seg_dist(q, vec2(pa_x, -20.16), vec2(L, -20.16)));
	d = min(d, seg_dist(q, vec2(pa_x, 20.16), vec2(L, 20.16)));
	d = min(d, seg_dist(q, vec2(ga_x, -9.16), vec2(ga_x, 9.16)));
	d = min(d, seg_dist(q, vec2(ga_x, -9.16), vec2(L, -9.16)));
	d = min(d, seg_dist(q, vec2(ga_x, 9.16), vec2(L, 9.16)));
	vec2 spot = vec2(L - 11.0, 0.0);
	d = min(d, max(length(q - spot) - 0.11, 0.0));
	// penalty arc (only outside the penalty area)
	float arc = abs(length(q - spot) - 9.15);
	if (q.x < pa_x) {
		d = min(d, arc);
	}
	// corner arcs
	vec2 c = vec2(abs(p.x), abs(p.y));
	float ca = abs(length(c - vec2(L, W)) - 1.0);
	if (c.x <= L && c.y <= W) {
		d = min(d, ca);
	}
	return d;
}

void fragment() {
	vec2 p = wpos.xz;
	// mowing stripes across the length, softened edge
	float sx = (p.x + half_length) / stripe_width;
	float band = mod(floor(sx), 2.0);
	float edge = abs(fract(sx) - 0.5) * 2.0;
	float bandmix = mix(band, 0.5, smoothstep(0.96, 1.0, edge) * 0.5);
	vec3 g = mix(grass_a, grass_b, bandmix);
	// large and small scale variation
	float n1 = texture(noise_tex, p * 0.021).r;
	float n2 = texture(noise_tex, p * 0.37 + vec2(0.3, 0.7)).r;
	float n3 = texture(noise_tex, p * 2.9).r;
	g *= 0.88 + 0.22 * n1;
	g *= 0.93 + 0.12 * n2;
	g *= 0.95 + 0.08 * n3;
	// wear in the goalmouths and the centre
	vec2 q = vec2(abs(p.x), p.y);
	float wm = exp(-pow(length((q - vec2(half_length - 4.0, 0.0)) * vec2(0.35, 0.22)), 2.0));
	wm += 0.5 * exp(-pow(length(p * vec2(0.18, 0.18)), 2.0));
	g = mix(g, grass_dry, clamp(wm * wear * (0.6 + 0.6 * n2), 0.0, 0.6));
	// outside the field of play: plain, slightly darker grass
	bool outside = abs(p.x) > half_length + 0.06 || abs(p.y) > half_width + 0.06;
	if (outside) {
		g = mix(grass_a, grass_b, 0.35) * (0.86 + 0.18 * n1) * (0.94 + 0.1 * n2);
	}
	// markings (anti-aliased)
	float d = markings(p);
	float aa = max(length(fwidth(p)) * 0.75, 0.002);
	float lm = 1.0 - smoothstep(line_w * 0.5 - aa, line_w * 0.5 + aa, d);
	// fade lines a touch when they are far smaller than a pixel to avoid shimmer
	lm *= clamp(line_w / (aa * 1.2), 0.35, 1.0);
	vec3 col = mix(g, line_col * (0.92 + 0.08 * n3), lm);
	ALBEDO = col;
	ROUGHNESS = mix(0.86, 0.75, lm);
	SPECULAR = 0.32;
	NORMAL_MAP = texture(noise_nrm, p * 0.9).rgb;
	NORMAL_MAP_DEPTH = mix(0.35, 0.1, lm);
}
