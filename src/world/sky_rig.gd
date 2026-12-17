class_name SkyRig
extends Node3D
## Owns the WorldEnvironment, sun and moon lights and drives them from WorldClock
## using the physically based Atmosphere model (sky stays realistic, world is clay).

var env: Environment
var world_env: WorldEnvironment
var sun: DirectionalLight3D
var moon: DirectionalLight3D
var sky_mat: ShaderMaterial
var _cloud_time := 0.0
var _atmo_timer := 0.0
var _sun_col := Color(1, 1, 1)
var _amb_col := Color(0.5, 0.55, 0.65)
var _hor_col := Color(0.8, 0.7, 0.6)
var _zen_col := Color(0.3, 0.45, 0.8)
var _t_sun_col := Color(1, 1, 1)
var _t_amb_col := Color(0.5, 0.55, 0.65)
var _t_hor_col := Color(0.8, 0.7, 0.6)
var _t_zen_col := Color(0.3, 0.45, 0.8)
var fog_base_density := 0.0006
var override_hour := -1.0
var shadows_allowed := true

func _ready() -> void:
	_build()
	_update_atmosphere(true)
	_apply(0.0)
	Events.settings_changed.connect(_on_settings)
	_on_settings()

func _build() -> void:
	sky_mat = ShaderMaterial.new()
	sky_mat.shader = load("res://shaders/sky.gdshader")
	sky_mat.set_shader_parameter("cloud_a", Assets.cloud_tex_a)
	sky_mat.set_shader_parameter("cloud_b", Assets.cloud_tex_b)
	var sky := Sky.new()
	sky.sky_material = sky_mat
	sky.radiance_size = Sky.RADIANCE_SIZE_64
	sky.process_mode = Sky.PROCESS_MODE_INCREMENTAL
	env = Environment.new()
	env.background_mode = Environment.BG_SKY
	env.sky = sky
	env.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	env.reflected_light_source = Environment.REFLECTION_SOURCE_SKY
	env.tonemap_mode = Environment.TONE_MAPPER_ACES
	env.tonemap_exposure = 1.05
	env.tonemap_white = 6.0
	env.glow_enabled = true
	env.glow_intensity = 0.55
	env.glow_strength = 1.0
	env.glow_bloom = 0.04
	env.glow_hdr_threshold = 1.15
	env.glow_blend_mode = Environment.GLOW_BLEND_MODE_SOFTLIGHT
	env.fog_enabled = true
	env.fog_mode = Environment.FOG_MODE_EXPONENTIAL
	env.fog_density = fog_base_density
	env.fog_sky_affect = 0.0
	env.fog_aerial_perspective = 0.35
	env.adjustment_enabled = true
	env.adjustment_saturation = 1.12
	env.adjustment_contrast = 1.04
	world_env = WorldEnvironment.new()
	world_env.environment = env
	add_child(world_env)

	sun = DirectionalLight3D.new()
	sun.name = "Sun"
	sun.shadow_enabled = true
	sun.directional_shadow_mode = DirectionalLight3D.SHADOW_PARALLEL_2_SPLITS
	sun.directional_shadow_max_distance = 80.0
	sun.directional_shadow_split_1 = 0.22
	sun.directional_shadow_blend_splits = true
	sun.shadow_bias = 0.09
	sun.shadow_normal_bias = 2.2
	sun.shadow_blur = 1.6
	sun.light_angular_distance = 0.6
	add_child(sun)
	moon = DirectionalLight3D.new()
	moon.name = "Moon"
	moon.shadow_enabled = false
	moon.directional_shadow_mode = DirectionalLight3D.SHADOW_PARALLEL_2_SPLITS
	moon.directional_shadow_max_distance = 50.0
	moon.light_color = Color(0.62, 0.72, 1.0)
	add_child(moon)

func _on_settings() -> void:
	var qd: Dictionary = Settings.quality()
	sun.directional_shadow_max_distance = qd.shadow_distance
	moon.directional_shadow_max_distance = qd.shadow_distance * 0.6
	env.glow_enabled = qd.glow
	var vd: float = qd.view_distance
	fog_base_density = clampf(0.22 / vd, 0.00035, 0.0012)

func hour() -> float:
	return override_hour if override_hour >= 0.0 else WorldClock.hours()

func _process(delta: float) -> void:
	_atmo_timer -= delta
	if _atmo_timer <= 0.0:
		_atmo_timer = 0.35
		_update_atmosphere(false)
	_apply(delta)

func _sun_dir() -> Vector3:
	if override_hour >= 0.0:
		var saved := WorldClock.time_of_day
		WorldClock.time_of_day = override_hour * 3600.0
		var d := WorldClock.sun_direction()
		WorldClock.time_of_day = saved
		return d
	return WorldClock.sun_direction()

func _moon_dir() -> Vector3:
	if override_hour >= 0.0:
		var saved := WorldClock.time_of_day
		WorldClock.time_of_day = override_hour * 3600.0
		var d := WorldClock.moon_direction()
		WorldClock.time_of_day = saved
		return d
	return WorldClock.moon_direction()

func _update_atmosphere(instant: bool) -> void:
	var sd := _sun_dir()
	var mie := 1.0 + WorldClock.haze * 5.0
	var tr := Atmosphere.transmittance(sd, mie)
	# zenith / horizon / ambient colours
	var zen := Atmosphere.sky_radiance(Vector3.UP, sd, mie)
	var flat := Vector3(sd.x, 0.0, sd.z).normalized() if absf(sd.y) < 0.999 else Vector3.FORWARD
	var hor_to := Atmosphere.sky_radiance((flat + Vector3(0, 0.06, 0)).normalized(), sd, mie)
	var hor_away := Atmosphere.sky_radiance((-flat + Vector3(0, 0.06, 0)).normalized(), sd, mie)
	var side := Atmosphere.sky_radiance((flat.cross(Vector3.UP) + Vector3(0, 0.2, 0)).normalized(), sd, mie)
	var hor := hor_to * 0.45 + hor_away * 0.3 + side * 0.25
	var amb := zen * 0.35 + hor * 0.35 + side * 0.3
	_t_sun_col = Color(tr.x, tr.y, tr.z)
	_t_zen_col = Atmosphere.to_color(zen)
	_t_hor_col = Atmosphere.to_color(hor)
	_t_amb_col = Atmosphere.to_color(amb)
	if instant:
		_sun_col = _t_sun_col
		_zen_col = _t_zen_col
		_hor_col = _t_hor_col
		_amb_col = _t_amb_col

func _apply(delta: float) -> void:
	var k := clampf(delta * 2.0, 0.0, 1.0)
	_sun_col = _sun_col.lerp(_t_sun_col, k)
	_zen_col = _zen_col.lerp(_t_zen_col, k)
	_hor_col = _hor_col.lerp(_t_hor_col, k)
	_amb_col = _amb_col.lerp(_t_amb_col, k)
	var sd := _sun_dir()
	var md := _moon_dir()
	var day := clampf(remap(sd.y, -0.1, 0.18, 0.0, 1.0), 0.0, 1.0)
	var night := 1.0 - clampf(remap(sd.y, -0.2, 0.0, 0.0, 1.0), 0.0, 1.0)
	var moon_up := clampf(remap(md.y, -0.05, 0.25, 0.0, 1.0), 0.0, 1.0)

	# --- sun light -------------------------------------------------------------
	var sc := _sun_col
	var lum := maxf(sc.r * 0.3 + sc.g * 0.59 + sc.b * 0.11, 0.0001)
	var hue := Color(sc.r / lum, sc.g / lum, sc.b / lum).clamp(Color(0, 0, 0), Color(3, 3, 3))
	# artistic warmth: slightly push golden hour
	var golden := clampf(1.0 - absf(sd.y - 0.08) * 6.0, 0.0, 1.0)
	hue = hue.lerp(Color(1.25, 0.82, 0.55), golden * 0.25)
	# keep sunsets orange-gold instead of pure red
	hue = hue.lerp(Color(1.3, 0.85, 0.6), clampf(remap(sd.y, 0.12, -0.02, 0.0, 0.45), 0.0, 0.45))
	sun.light_color = Color(hue.r, hue.g, hue.b).clamp(Color(0, 0, 0), Color(1.6, 1.6, 1.6))
	sun.light_energy = clampf(lum, 0.0, 1.0) * lerpf(1.6, 1.3, clampf(sd.y, 0.0, 1.0)) * smoothstep(-0.03, 0.06, sd.y)
	sun.visible = sun.light_energy > 0.01
	if sd.y > -0.2:
		sun.look_at_from_position(Vector3.ZERO, -sd, Vector3.UP if absf(sd.y) < 0.99 else Vector3.FORWARD)
	# --- moon light ------------------------------------------------------------
	moon.light_energy = 0.2 * night * moon_up * (0.5 + 0.5 * sin(WorldClock.moon_phase * PI))
	moon.visible = moon.light_energy > 0.01
	if md.y > -0.2:
		moon.look_at_from_position(Vector3.ZERO, -md, Vector3.UP if absf(md.y) < 0.99 else Vector3.FORWARD)
	# Only one directional light casts shadows (mobile budget).
	sun.shadow_enabled = shadows_allowed and sun.light_energy > 0.05
	moon.shadow_enabled = shadows_allowed and not sun.shadow_enabled and moon.light_energy > 0.05

	# --- ambient & fog -------------------------------------------------------------
	var amb_final := gradient(AMB_KEYS, sd.y)
	# moonlight lifts the night a little
	amb_final = amb_final.lerp(Color(0.16, 0.2, 0.38), night * moon_up * 0.35)
	amb_final = amb_final.lerp(Color(0.58, 0.55, 0.52), WorldClock.haze * 0.3 + WorldClock.rain * 0.25)
	env.ambient_light_color = amb_final
	env.ambient_light_energy = lerpf(0.62, 0.95, night)
	var fogc := gradient(FOG_KEYS, sd.y)
	fogc = fogc.lerp(Color(0.86, 0.7, 0.52), WorldClock.haze * 0.65)
	fogc = fogc.lerp(Color(0.55, 0.57, 0.6), WorldClock.rain * 0.5)
	env.fog_light_color = fogc
	env.fog_light_energy = 1.0
	env.fog_sun_scatter = 0.2 * day
	env.fog_density = fog_base_density * (1.0 + WorldClock.haze * 3.5 + WorldClock.rain * 1.5 + golden * 0.5 + night * 0.3)
	env.tonemap_exposure = lerpf(lerpf(0.98, 0.86, clampf(sd.y * 1.5, 0.0, 1.0)), 1.12, night)
	sky_mat.set_shader_parameter("haze_color", fogc)

	# --- sky uniforms ------------------------------------------------------------------
	_cloud_time += delta * (0.4 + WorldClock.wind_strength) * (WorldClock.time_scale / 40.0)
	sky_mat.set_shader_parameter("sun_dir", sd)
	sky_mat.set_shader_parameter("moon_dir", md)
	sky_mat.set_shader_parameter("moon_phase", WorldClock.moon_phase)
	sky_mat.set_shader_parameter("star_rot", WorldClock.star_rotation() if override_hour < 0.0 else override_hour / 24.0 * TAU)
	sky_mat.set_shader_parameter("cloud_coverage", WorldClock.cloud_coverage)
	sky_mat.set_shader_parameter("cloud_time", _cloud_time)
	var sun_vis := smoothstep(-0.06, 0.04, sd.y)
	var cloud_light := Color(sc.r, sc.g, sc.b) * 1.25 * sun_vis
	cloud_light += Color(0.16, 0.18, 0.26) * night * moon_up
	sky_mat.set_shader_parameter("sun_light", cloud_light)
	sky_mat.set_shader_parameter("sky_ambient", gradient(FOG_KEYS, sd.y) * lerpf(0.75, 0.55, night))
	sky_mat.set_shader_parameter("haze", WorldClock.haze)
	sky_mat.set_shader_parameter("exposure", 1.0)

	# --- global shader params -----------------------------------------------------------
	RenderingServer.global_shader_parameter_set("clay_night", clampf(1.0 - day * 1.4, 0.0, 1.0))
	RenderingServer.global_shader_parameter_set("clay_ambient", 0.35 + 0.65 * day)
	RenderingServer.global_shader_parameter_set("sun_world_dir", sd)

func snap() -> void:
	## Jump all smoothed colours to their targets (teleports, time skips, screenshots).
	_update_atmosphere(true)
	_apply(0.0)

# Art-directed ambient / fog gradients keyed by sun elevation (sun.y).
const AMB_KEYS := [
	[-0.40, Color(0.075, 0.095, 0.24)],
	[-0.14, Color(0.15, 0.13, 0.31)],
	[-0.04, Color(0.40, 0.29, 0.46)],
	[0.04, Color(0.70, 0.46, 0.44)],
	[0.16, Color(0.74, 0.60, 0.52)],
	[0.40, Color(0.62, 0.64, 0.70)],
	[1.00, Color(0.62, 0.67, 0.76)],
]
const FOG_KEYS := [
	[-0.40, Color(0.06, 0.07, 0.15)],
	[-0.14, Color(0.13, 0.11, 0.24)],
	[-0.04, Color(0.52, 0.36, 0.50)],
	[0.04, Color(0.95, 0.62, 0.48)],
	[0.16, Color(0.95, 0.78, 0.62)],
	[0.40, Color(0.78, 0.82, 0.88)],
	[1.00, Color(0.74, 0.82, 0.92)],
]

static func gradient(keys: Array, y: float) -> Color:
	if y <= keys[0][0]:
		return keys[0][1]
	for i in range(1, keys.size()):
		if y <= keys[i][0]:
			var t: float = (y - keys[i - 1][0]) / (keys[i][0] - keys[i - 1][0])
			t = t * t * (3.0 - 2.0 * t)
			return (keys[i - 1][1] as Color).lerp(keys[i][1], t)
	return keys[keys.size() - 1][1]

func night_factor() -> float:
	var sd := _sun_dir()
	return 1.0 - clampf(remap(sd.y, -0.15, 0.05, 0.0, 1.0), 0.0, 1.0)
