shader_type spatial;
// One spectator per instance (a quad facing the pitch). The silhouette (head,
// hair, torso, arms) is drawn procedurally; colours and personality come from
// INSTANCE_CUSTOM (rgb = shirt, a = random seed). "excitement" makes the crowd
// stand, bounce and raise their arms (goals, chances).
render_mode cull_disabled, diffuse_lambert, specular_disabled;

uniform float excitement : hint_range(0.0, 1.0) = 0.0;
uniform float brightness = 1.0;
uniform float wave_phase = 0.0;

varying vec4 data;
varying float arms;

float sd_round_box(vec2 p, vec2 b, float r) {
	vec2 q = abs(p) - b + r;
	return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

float sd_segment(vec2 p, vec2 a, vec2 b) {
	vec2 pa = p - a, ba = b - a;
	float h = clamp(dot(pa, ba) / dot(ba, ba), 0.0, 1.0);
	return length(pa - ba * h);
}

void vertex() {
	data = INSTANCE_CUSTOM;
	float rnd = INSTANCE_CUSTOM.a;
	float lively = step(0.3, fract(rnd * 7.31));
	float t = TIME * (1.5 + fract(rnd * 3.3) * 1.2) + rnd * 40.0;
	float bounce = max(0.0, sin(t * 6.2831)) * 0.32 * excitement * lively;
	float idle = sin(TIME * 0.7 + rnd * 23.0) * 0.012;
	VERTEX.y += bounce + idle;
	arms = clamp(excitement * 1.6 - fract(rnd * 5.17), 0.0, 1.0);
}

void fragment() {
	float rnd = data.a;
	// quad UV: x 0..1 left to right, y 0 at the top
	vec2 p = vec2(UV.x - 0.5, 1.0 - UV.y);
	float head = length((p - vec2(0.0, 0.79)) * vec2(1.0, 0.95)) - 0.12;
	float torso = sd_round_box(p - vec2(0.0, 0.33), vec2(0.27, 0.34), 0.12);
	float lift = arms * 0.45;
	float arm_l = sd_segment(p, vec2(-0.22, 0.58), vec2(-0.31, 0.2 + lift * 1.5)) - 0.055;
	float arm_r = sd_segment(p, vec2(0.22, 0.58), vec2(0.31, 0.2 + lift * 1.5)) - 0.055;
	float d = min(min(head, torso), min(arm_l, arm_r));
	if (d > 0.0) {
		discard;
	}
	float tone = fract(rnd * 13.71);
	vec3 skin = mix(vec3(0.93, 0.76, 0.62), vec3(0.32, 0.2, 0.13), tone * tone);
	vec3 hair = mix(vec3(0.05, 0.04, 0.03), vec3(0.45, 0.32, 0.18), step(0.8, fract(rnd * 3.9)));
	vec3 col = data.rgb;
	if (head < 0.0) {
		col = (p.y > 0.84 + 0.04 * sin(rnd * 50.0)) ? hair : skin;
	} else if (min(arm_l, arm_r) < 0.0 && torso > 0.0) {
		col = mix(data.rgb, skin, step(0.55, fract(rnd * 2.7)) * step(p.y, 0.25 + lift));
	}
	ALBEDO = col * 0.9 * brightness;
	ROUGHNESS = 1.0;
}
