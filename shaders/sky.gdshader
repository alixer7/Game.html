shader_type sky;
render_mode use_quarter_res_pass;

// Realistic atmospheric sky (deliberately NOT clay-styled):
//  * single-scattering Rayleigh + Mie + ozone atmosphere (raymarched at 1/4 res)
//  * procedural lit cloud layer on a curved shell
//  * stars with twinkle + faint Milky Way, rotating with time
//  * moon disc with crescent phase, maria and halo; sun disc with limb darkening

uniform vec3 sun_dir = vec3(0.0, 1.0, 0.0);
uniform vec3 moon_dir = vec3(0.0, -1.0, 0.0);
uniform float moon_phase = 0.3;
uniform float star_rot = 0.0;
uniform float cloud_coverage : hint_range(0.0, 1.0) = 0.4;
uniform float cloud_time = 0.0;
uniform vec2 cloud_wind = vec2(1.0, 0.3);
uniform sampler2D cloud_a : repeat_enable, filter_linear_mipmap;
uniform sampler2D cloud_b : repeat_enable, filter_linear_mipmap;
uniform vec3 sun_light : source_color = vec3(1.0);
uniform vec3 sky_ambient : source_color = vec3(0.4, 0.5, 0.7);
uniform float exposure = 1.0;
uniform float mie_scale = 1.0;
uniform float haze = 0.0;
uniform vec3 haze_color : source_color = vec3(0.85, 0.7, 0.55);
uniform vec3 night_zenith : source_color = vec3(0.012, 0.018, 0.05);
uniform vec3 night_horizon : source_color = vec3(0.05, 0.05, 0.11);
uniform float sun_intensity = 22.0;
uniform float sun_disc_scale = 1.8;
uniform float moon_size = 0.034;

const float RE = 6360e3;
const float RA = 6420e3;
const vec3 BR = vec3(5.802e-6, 13.558e-6, 33.1e-6);
const float BM = 3.996e-6;
const float BM_EXT = 4.44e-6;
const vec3 BO = vec3(0.650e-6, 1.881e-6, 0.085e-6);
const float HR = 8000.0;
const float HM = 1200.0;

vec2 ray_sphere(vec3 ro, vec3 rd, float r) {
	float b = dot(ro, rd);
	float c = dot(ro, ro) - r * r;
	float d = b * b - c;
	if (d < 0.0) {
		return vec2(-1.0, -1.0);
	}
	d = sqrt(d);
	return vec2(-b - d, -b + d);
}

vec3 dens(float h) {
	return vec3(exp(-h / HR), exp(-h / HM), max(0.0, 1.0 - abs(h - 25000.0) / 15000.0));
}

vec3 atmosphere(vec3 rd, vec3 sd, int steps) {
	vec3 ro = vec3(0.0, RE + 80.0, 0.0);
	rd.y = max(rd.y, -0.02);
	rd = normalize(rd);
	vec2 ta = ray_sphere(ro, rd, RA);
	float tmax = ta.y;
	vec2 tg = ray_sphere(ro, rd, RE);
	if (tg.x > 0.0) {
		tmax = tg.x;
	}
	float dt = tmax / float(steps);
	vec3 sr = vec3(0.0);
	vec3 sm = vec3(0.0);
	vec3 od = vec3(0.0);
	float ms = mie_scale * (1.0 + haze * 6.0);
	for (int i = 0; i < steps; i++) {
		float t = (float(i) + 0.5) * dt;
		vec3 p = ro + rd * t;
		float h = length(p) - RE;
		vec3 d = dens(h) * dt;
		od += d;
		vec2 tsh = ray_sphere(p, sd, RE);
		if (tsh.x > 0.0) {
			continue;
		}
		vec2 tl = ray_sphere(p, sd, RA);
		float dl = tl.y / 4.0;
		vec3 odl = vec3(0.0);
		for (int j = 0; j < 4; j++) {
			vec3 q = p + sd * ((float(j) + 0.5) * dl);
			odl += dens(length(q) - RE) * dl;
		}
		vec3 tau = BR * (od.x + odl.x) + BM_EXT * ms * (od.y + odl.y) + BO * (od.z + odl.z);
		vec3 att = exp(-tau);
		sr += d.x * att;
		sm += d.y * att;
	}
	float mu = dot(rd, sd);
	float pr = 3.0 / (16.0 * PI) * (1.0 + mu * mu);
	float g = 0.76;
	float pm = 3.0 / (8.0 * PI) * ((1.0 - g * g) * (1.0 + mu * mu)) / ((2.0 + g * g) * pow(1.0 + g * g - 2.0 * g * mu, 1.5));
	return sun_intensity * (sr * BR * pr + sm * BM * ms * pm);
}

vec3 hash33(vec3 p) {
	p = fract(p * vec3(0.1031, 0.1030, 0.0973));
	p += dot(p, p.yxz + 33.33);
	return fract((p.xxy + p.yxx) * p.zyx);
}

vec3 rot_y(vec3 v, float a) {
	float c = cos(a);
	float s = sin(a);
	return vec3(c * v.x + s * v.z, v.y, -s * v.x + c * v.z);
}

vec3 rot_x(vec3 v, float a) {
	float c = cos(a);
	float s = sin(a);
	return vec3(v.x, c * v.y - s * v.z, s * v.y + c * v.z);
}

float star_layer(vec3 d, float scale, float thresh) {
	vec3 p = d * scale;
	vec3 cell = floor(p);
	vec3 h = hash33(cell);
	vec3 c = cell + 0.2 + h * 0.6;
	float dist = length(p - c);
	float present = step(thresh, h.x);
	float size = 0.06 + 0.1 * h.y;
	float b = smoothstep(size, 0.0, dist) * present;
	float tw = 0.65 + 0.35 * sin(TIME * (2.0 + 6.0 * h.z) + h.y * 60.0);
	return b * tw * (0.4 + 1.6 * pow(h.z, 3.0));
}

vec3 star_field(vec3 d, float vis) {
	if (vis <= 0.001) {
		return vec3(0.0);
	}
	// celestial pole tilted by latitude, rotation with the time of day
	vec3 sd = rot_x(d, radians(-31.0));
	sd = rot_y(sd, star_rot);
	float s = star_layer(sd, 180.0, 0.82) + star_layer(sd, 330.0, 0.9) * 0.7;
	vec3 h = hash33(floor(sd * 180.0));
	vec3 tintc = mix(vec3(0.75, 0.85, 1.0), vec3(1.0, 0.85, 0.7), h.y);
	// faint milky way band
	float band = exp(-pow(dot(sd, normalize(vec3(0.3, 0.2, 1.0))) * 4.0, 2.0));
	float mw = band * (0.4 + 0.6 * texture(cloud_b, sd.xz * 1.7 + sd.y).r);
	return (tintc * s * 1.6 + vec3(0.55, 0.6, 0.8) * mw * 0.035) * vis;
}

vec4 clouds(vec3 rd, vec3 sky_col) {
	if (rd.y <= 0.005) {
		return vec4(0.0);
	}
	// intersect a curved cloud shell at 2.2 km
	float rc = RE + 2200.0;
	vec3 ro = vec3(0.0, RE + 80.0, 0.0);
	vec2 t = ray_sphere(ro, rd, rc);
	vec3 hit = ro + rd * t.y;
	vec2 uv = hit.xz * 0.00011;
	vec2 w = cloud_wind * cloud_time;
	float n1 = texture(cloud_a, uv + w * 0.010).r;
	float n2 = texture(cloud_b, uv * 2.7 + w * 0.018).r;
	float n3 = texture(cloud_a, uv * 7.3 - w * 0.025).r;
	float base = n1 * 0.6 + n2 * 0.28 + n3 * 0.12;
	float cov = cloud_coverage;
	float d = smoothstep(1.0 - cov - 0.08, 1.0 - cov + 0.3, base);
	// light: march a little toward the sun across the layer
	vec2 sdir = normalize(sun_dir.xz + vec2(0.0001)) * 0.012;
	float ls = texture(cloud_a, uv + w * 0.010 + sdir).r * 0.6 + texture(cloud_b, (uv + sdir) * 2.7 + w * 0.018).r * 0.4;
	float ld = smoothstep(1.0 - cov - 0.08, 1.0 - cov + 0.3, ls);
	float light = exp(-ld * 2.2) * 0.85 + 0.15;
	float mu = dot(rd, sun_dir);
	float fwd = pow(max(mu, 0.0), 6.0) * 1.4;
	float powder = 1.0 - exp(-d * 4.0);
	vec3 lit = sun_light * (light * (0.85 + fwd)) * powder;
	vec3 amb = sky_ambient * (0.55 + 0.45 * (1.0 - d));
	vec3 col = amb + lit;
	// thin edges glow (silver lining)
	col += sun_light * fwd * (1.0 - d) * d * 2.0;
	float horizon = smoothstep(0.0, 0.12, rd.y);
	float a = clamp(d * 1.15, 0.0, 1.0) * horizon;
	// distant clouds fade into the sky colour
	col = mix(sky_col, col, smoothstep(0.0, 0.22, rd.y) * 0.85 + 0.15);
	return vec4(col, a);
}

vec3 moon_disc(vec3 rd, out float mask) {
	mask = 0.0;
	float c = dot(rd, moon_dir);
	float cr = cos(moon_size);
	vec3 halo = vec3(0.0);
	float glow = exp((c - 1.0) * 900.0) * 0.25 + exp((c - 1.0) * 70.0) * 0.06;
	halo = vec3(0.6, 0.68, 0.85) * glow;
	if (c < cr) {
		return halo;
	}
	vec3 up = abs(moon_dir.y) < 0.99 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0);
	vec3 mx = normalize(cross(up, moon_dir));
	vec3 my = cross(moon_dir, mx);
	vec2 q = vec2(dot(rd, mx), dot(rd, my)) / sin(moon_size);
	float r2 = dot(q, q);
	if (r2 > 1.0) {
		return halo;
	}
	vec3 n = vec3(q, sqrt(1.0 - r2));
	// crescent tilt so the horns point up-ish, like the traditional crescent
	float ph = moon_phase * TAU;
	vec3 l = normalize(vec3(sin(ph) * 0.95, 0.25 * sin(ph), -cos(ph)));
	float lit = smoothstep(-0.04, 0.08, dot(n, l));
	float maria = texture(cloud_b, q * 0.35 + 0.3).r;
	float albedo = 0.78 + 0.22 * smoothstep(0.35, 0.75, maria);
	float limb = 0.75 + 0.25 * n.z;
	mask = smoothstep(1.0, 0.94, r2);
	vec3 moonc = vec3(1.0, 0.97, 0.88) * albedo * limb * lit * 2.6;
	moonc += vec3(0.05, 0.06, 0.09) * (1.0 - lit);  // earthshine
	return mix(halo, moonc, mask);
}

void sky() {
	vec3 rd = EYEDIR;
	if (AT_QUARTER_RES_PASS) {
		COLOR = atmosphere(rd, sun_dir, 12) * exposure;
		ALPHA = 1.0;
	} else {
		vec3 col;
		if (AT_CUBEMAP_PASS) {
			col = atmosphere(rd, sun_dir, 6) * exposure;
		} else {
			col = QUARTER_RES_COLOR.rgb;
		}
		float sun_h = sun_dir.y;
		float night = 1.0 - smoothstep(-0.18, 0.02, sun_h);
		// night sky base (moon-lit gradient)
		float up = clamp(rd.y, 0.0, 1.0);
		vec3 nb = mix(night_horizon, night_zenith, pow(up, 0.5));
		nb += vec3(0.08, 0.09, 0.14) * pow(max(dot(rd, moon_dir), 0.0), 8.0) * step(0.0, moon_dir.y);
		col += nb * night;
		// dust / haze tint near the horizon
		col = mix(col, haze_color * (dot(col, vec3(0.33)) + 0.02), haze * 0.55 * (1.0 - up));
		if (!AT_CUBEMAP_PASS) {
			// stars & moon
			col += star_field(rd, night * (1.0 - haze * 0.8) * smoothstep(-0.02, 0.15, rd.y));
			float mmask;
			vec3 moonc = moon_disc(rd, mmask);
			float mvis = smoothstep(-0.05, 0.03, moon_dir.y) * (0.25 + 0.75 * night);
			col = mix(col + moonc * mvis * (1.0 - mmask), moonc, mmask * mvis);
			// sun disc
			float sc = dot(rd, sun_dir);
			float sr = 0.0093 * sun_disc_scale;
			float sdisk = smoothstep(cos(sr), cos(sr * 0.85), sc);
			vec3 sunc = sun_light * 30.0 * (0.6 + 0.4 * sqrt(max(0.0, 1.0 - pow(acos(min(sc, 1.0)) / sr, 2.0))));
			col += sunc * sdisk * step(-0.01, rd.y);
		}
		// clouds
		vec4 cl = clouds(rd, col);
		col = mix(col, cl.rgb * exposure, cl.a);
		// below horizon: blend to the fog/haze colour so distant ground meets the sky
		if (rd.y < 0.0) {
			col = mix(col, haze_color * 0.85, smoothstep(0.0, -0.08, rd.y));
		}
		COLOR = col;
	}
}
