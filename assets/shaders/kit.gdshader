// Team kit shader for the footballer body mesh.
// The body texture set (see tools/textures/make_kit_textures.py) splits the original
// Rocketbox footballer texture into garment masks + fabric detail so any team colours,
// stripes, contrasting sleeves, trim, boots colour, skin tone and shirt number can be
// rendered from one mesh.
shader_type spatial;
render_mode cull_back, diffuse_burley, specular_schlick_ggx;

uniform sampler2D tex_skin : source_color, filter_linear_mipmap_anisotropic;
uniform sampler2D tex_normal : hint_normal, filter_linear_mipmap_anisotropic;
uniform sampler2D tex_mask_a : filter_linear_mipmap;              // R shirt G shorts B socks A boots
uniform sampler2D tex_mask_b : filter_linear_mipmap_anisotropic;  // R pattern G trim B detail/2 A sleeves
uniform sampler2D tex_digits : filter_linear_mipmap;              // R fill G outline, 10 cells

uniform vec3 shirt_a : source_color = vec3(0.92);
uniform vec3 shirt_b : source_color = vec3(0.08);
uniform vec3 sleeve_col : source_color = vec3(0.08);
uniform vec3 shorts_a : source_color = vec3(0.08);
uniform vec3 shorts_b : source_color = vec3(0.92);
uniform vec3 socks_a : source_color = vec3(0.92);
uniform vec3 socks_b : source_color = vec3(0.08);
uniform vec3 trim_col : source_color = vec3(0.95, 0.35, 0.05);
uniform vec3 boots_col : source_color = vec3(1.0);
uniform vec3 skin_tint : source_color = vec3(1.0);
uniform vec3 number_fill : source_color = vec3(1.0);
uniform vec3 number_outline : source_color = vec3(0.05);
uniform float stripes : hint_range(0.0, 1.0) = 1.0;
uniform float sock_hoops : hint_range(0.0, 1.0) = 1.0;
uniform float shorts_accent : hint_range(0.0, 1.0) = 1.0;
uniform int number = 10;
uniform vec4 back_rect = vec4(0.44189, 0.20752, 0.11963, 0.15967);
uniform vec4 shorts_rect = vec4(0.15332, 0.14355, 0.03809, 0.04785);
uniform float detail_strength = 1.5;
uniform float highlight : hint_range(0.0, 1.0) = 0.0;

// returns (fill, outline) coverage of the shirt number inside a UV rectangle
vec2 number_mask(vec2 uv, vec4 rect, bool flip, vec2 dx, vec2 dy) {
	vec2 l = (uv - rect.xy) / rect.zw;
	vec2 ldx = dx / rect.zw;
	vec2 ldy = dy / rect.zw;
	if (flip) {
		l = vec2(1.0) - l;
		ldx = -ldx;
		ldy = -ldy;
	}
	if (l.x < 0.0 || l.x > 1.0 || l.y < 0.0 || l.y > 1.0) {
		return vec2(0.0);
	}
	int n = clamp(number, 0, 99);
	int d;
	vec2 c;
	if (n >= 10) {
		if (l.x < 0.5) {
			d = n / 10;
			c = vec2(l.x * 2.0, l.y);
		} else {
			d = n % 10;
			c = vec2(l.x * 2.0 - 1.0, l.y);
		}
	} else {
		if (l.x < 0.25 || l.x > 0.75) {
			return vec2(0.0);
		}
		d = n;
		c = vec2((l.x - 0.25) * 2.0, l.y);
	}
	vec2 auv = vec2((float(d) + c.x) * 0.1, c.y);
	vec2 sc = vec2(0.2, 1.0);
	return textureGrad(tex_digits, auv, ldx * sc, ldy * sc).rg;
}

void fragment() {
	vec2 uv = UV;
	vec2 dx = dFdx(uv);
	vec2 dy = dFdy(uv);
	vec4 ma = texture(tex_mask_a, uv);
	vec4 mb = texture(tex_mask_b, uv);
	vec3 base = texture(tex_skin, uv).rgb;
	float detail = pow(clamp(mb.b * 2.0, 0.3, 1.6), detail_strength);

	vec3 shirt = mix(shirt_a, shirt_b, mb.r * stripes);
	shirt = mix(shirt, sleeve_col, mb.a);
	vec3 shorts = mix(shorts_a, shorts_b, mb.r * shorts_accent);
	vec3 socks = mix(socks_a, socks_b, mb.r * sock_hoops);

	vec2 nb = number_mask(uv, back_rect, true, dx, dy);
	vec2 ns = number_mask(uv, shorts_rect, false, dx, dy);
	shirt = mix(shirt, number_outline, nb.g);
	shirt = mix(shirt, number_fill, nb.r);
	shorts = mix(shorts, number_outline, ns.g);
	shorts = mix(shorts, number_fill, ns.r);

	float g = ma.r + ma.g + ma.b;
	vec3 garment = (shirt * ma.r + shorts * ma.g + socks * ma.b) / max(g, 1e-3);
	garment = mix(garment, trim_col, mb.g);
	float numcov = max(max(nb.r, nb.g), max(ns.r, ns.g));
	garment *= mix(detail, sqrt(detail), numcov);

	float lum = dot(base, vec3(0.2126, 0.7152, 0.0722));
	vec3 boot = mix(base, boots_col * clamp(lum * 1.35, 0.0, 1.0), smoothstep(0.08, 0.3, lum));

	vec3 col = mix(base * skin_tint, garment, clamp(g, 0.0, 1.0));
	col = mix(col, boot, ma.a);
	ALBEDO = col;
	ROUGHNESS = mix(mix(0.55, 0.86, clamp(g, 0.0, 1.0)), 0.42, ma.a);
	SPECULAR = mix(0.45, 0.3, clamp(g, 0.0, 1.0));
	NORMAL_MAP = texture(tex_normal, uv).rgb;
	NORMAL_MAP_DEPTH = 1.0;
	RIM = 0.25 * clamp(g, 0.0, 1.0);
	RIM_TINT = 0.6;
	EMISSION = col * highlight * 0.35;
}
