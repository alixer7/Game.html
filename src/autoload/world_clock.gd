extends Node
## Time of day, sun/moon positions, day count, moon phase and weather.
## Everything that depends on the time of day reads from here.

const LATITUDE_DEG := 31.0
const DAY_SECONDS := 86400.0

## Game seconds per real second (40 -> one full day lasts 36 real minutes).
var time_scale := 40.0
## Night passes faster so players spend more time in the beautiful golden hours.
var night_speedup := 2.0
var paused := false

var time_of_day := 16.5 * 3600.0   # seconds since midnight
var day := 1
var moon_phase := 0.28             # 0..1 (0.5 = full moon)
var period := ""

var weather := "clear"
var cloud_coverage := 0.35
var wind_strength := 0.45
var haze := 0.0
var rain := 0.0
var _weather_target := {"cloud": 0.35, "wind": 0.45, "haze": 0.0, "rain": 0.0}
var _weather_timer := 300.0
var _rng := RandomNumberGenerator.new()

func _ready() -> void:
	_rng.seed = 7741
	_update_period()

func hours() -> float:
	return time_of_day / 3600.0

func set_hours(h: float) -> void:
	time_of_day = fposmod(h, 24.0) * 3600.0
	_update_period()

func is_night() -> bool:
	var h := hours()
	return h < 5.2 or h > 19.6

func daylight() -> float:
	## 0 at night, 1 in full day, smooth through twilight.
	return clampf(remap(sun_direction().y, -0.12, 0.25, 0.0, 1.0), 0.0, 1.0)

func _process(delta: float) -> void:
	if paused:
		return
	var speed := time_scale * speed_curve(hours())
	time_of_day += delta * speed
	if time_of_day >= DAY_SECONDS:
		time_of_day -= DAY_SECONDS
		day += 1
		moon_phase = fposmod(moon_phase + 0.085, 1.0)
		if moon_phase < 0.12 or moon_phase > 0.88:
			moon_phase = 0.15
	_update_period()
	_update_weather(delta * speed)

func speed_curve(h: float) -> float:
	## Slow down the golden hours and twilight, speed through the deep night.
	if h >= 16.8 and h < 19.6: return 0.55
	if h >= 4.8 and h < 6.6: return 0.6
	if is_night(): return night_speedup
	if h >= 10.5 and h < 15.0: return 1.25
	return 1.0

func _update_period() -> void:
	var h := hours()
	var p := "night"
	if h >= 4.5 and h < 6.5: p = "dawn"
	elif h >= 6.5 and h < 11.0: p = "morning"
	elif h >= 11.0 and h < 14.0: p = "noon"
	elif h >= 14.0 and h < 17.0: p = "afternoon"
	elif h >= 17.0 and h < 19.5: p = "dusk"
	elif h >= 19.5 and h < 21.0: p = "evening"
	if p != period:
		period = p
		if is_inside_tree():
			Events.time_period_changed.emit(p)

func _declination() -> float:
	# Gentle seasonal drift, fixed near late spring for long golden evenings.
	return deg_to_rad(14.0 + 4.0 * sin(day * 0.05))

func sun_direction() -> Vector3:
	return _celestial_dir((hours() - 12.0) / 24.0 * TAU, _declination())

func moon_direction() -> Vector3:
	# Artistic track: the moon rides high through the night sky.
	var h := (hours() - 12.0) / 24.0 * TAU + PI * 0.92
	return _celestial_dir(h, deg_to_rad(-4.0))

func _celestial_dir(hour_angle: float, decl: float) -> Vector3:
	var lat := deg_to_rad(LATITUDE_DEG)
	var u := sin(lat) * sin(decl) + cos(lat) * cos(decl) * cos(hour_angle)
	var e := -cos(decl) * sin(hour_angle)
	var n := cos(lat) * sin(decl) - sin(lat) * cos(decl) * cos(hour_angle)
	# World: +X east, -Z north, +Y up. Rotate slightly so sunsets align with the main avenue.
	var v := Vector3(e, u, -n).normalized()
	return v.rotated(Vector3.UP, deg_to_rad(-12.0))

func star_rotation() -> float:
	return (hours() / 24.0) * TAU

# --- Weather --------------------------------------------------------------------
func _update_weather(game_dt: float) -> void:
	_weather_timer -= game_dt / 60.0  # timer counts game minutes
	if _weather_timer <= 0.0:
		_pick_weather()
	var k := clampf(game_dt / 900.0, 0.0, 1.0)  # ~15 game minutes to blend
	cloud_coverage = lerpf(cloud_coverage, _weather_target.cloud, k)
	wind_strength = lerpf(wind_strength, _weather_target.wind, k)
	haze = lerpf(haze, _weather_target.haze, k)
	rain = lerpf(rain, _weather_target.rain, k)
	RenderingServer.global_shader_parameter_set("wind_strength", wind_strength)

func _pick_weather() -> void:
	var r := _rng.randf()
	var w := "clear"
	if r < 0.55: w = "clear"
	elif r < 0.78: w = "cloudy"
	elif r < 0.93: w = "windy"
	else: w = "rain"
	set_weather(w)
	_weather_timer = _rng.randf_range(120.0, 360.0)

func set_weather(w: String, instant := false) -> void:
	weather = w
	match w:
		"clear": _weather_target = {"cloud": 0.3, "wind": 0.35, "haze": 0.0, "rain": 0.0}
		"cloudy": _weather_target = {"cloud": 0.68, "wind": 0.55, "haze": 0.1, "rain": 0.0}
		"windy": _weather_target = {"cloud": 0.4, "wind": 1.0, "haze": 0.55, "rain": 0.0}
		"rain": _weather_target = {"cloud": 0.9, "wind": 0.7, "haze": 0.25, "rain": 1.0}
	if instant:
		cloud_coverage = _weather_target.cloud
		wind_strength = _weather_target.wind
		haze = _weather_target.haze
		rain = _weather_target.rain
	if is_inside_tree():
		Events.weather_changed.emit(w)

func save_state() -> Dictionary:
	return {"t": time_of_day, "day": day, "moon": moon_phase, "weather": weather}

func load_state(d: Dictionary) -> void:
	time_of_day = d.get("t", time_of_day)
	day = d.get("day", day)
	moon_phase = d.get("moon", moon_phase)
	set_weather(d.get("weather", "clear"), true)
