extends Node
## Audio: pooled 2D/3D sound effects with variations, ambience beds and adaptive
## music. Streams are looked up by name in res://assets/audio/**.

const SFX_DIR := "res://assets/audio/sfx/"
const MUSIC_DIR := "res://assets/audio/music/"
const AMB_DIR := "res://assets/audio/ambience/"

var _variants := {}          # name -> Array[AudioStream]
var _pool3d: Array[AudioStreamPlayer3D] = []
var _pool2d: Array[AudioStreamPlayer] = []
var _next3d := 0
var _next2d := 0
var _rng := RandomNumberGenerator.new()

func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS
	_setup_buses()
	for i in 24:
		var p := AudioStreamPlayer3D.new()
		p.bus = "SFX"
		p.unit_size = 6.0
		p.max_distance = 70.0
		p.attenuation_filter_cutoff_hz = 9000.0
		add_child(p)
		_pool3d.append(p)
	for i in 8:
		var p := AudioStreamPlayer.new()
		p.bus = "SFX"
		add_child(p)
		_pool2d.append(p)
	_index_dir(SFX_DIR)
	Events.settings_changed.connect(apply_volumes)
	apply_volumes()

func _setup_buses() -> void:
	for b in ["Music", "SFX", "Ambience", "UI"]:
		if AudioServer.get_bus_index(b) == -1:
			AudioServer.add_bus()
			var i := AudioServer.bus_count - 1
			AudioServer.set_bus_name(i, b)
			AudioServer.set_bus_send(i, "Master")

func apply_volumes() -> void:
	_set_vol("Master", Settings.get_value("master_volume", 0.9))
	_set_vol("Music", Settings.get_value("music_volume", 0.7))
	_set_vol("SFX", Settings.get_value("sfx_volume", 0.9))
	_set_vol("Ambience", Settings.get_value("ambience_volume", 0.8))

func _set_vol(bus: String, v: float) -> void:
	var i := AudioServer.get_bus_index(bus)
	if i >= 0:
		AudioServer.set_bus_volume_db(i, linear_to_db(maxf(v, 0.0001)))

func _index_dir(dir: String) -> void:
	var da := DirAccess.open(dir)
	if da == null:
		return
	for f in da.get_files():
		var fname := f.trim_suffix(".import").trim_suffix(".remap")
		if not (fname.ends_with(".ogg") or fname.ends_with(".wav")):
			continue
		var base := fname.get_basename()
		# variants: name_1.ogg, name_2.ogg -> "name"
		var key := base
		var parts := base.rsplit("_", true, 1)
		if parts.size() == 2 and parts[1].is_valid_int():
			key = parts[0]
		if not _variants.has(key):
			_variants[key] = []
		var path := dir + fname
		if not (_variants[key] as Array).has(path):
			_variants[key].append(path)

func _stream(sound: String) -> AudioStream:
	var v: Array = _variants.get(sound, [])
	if v.is_empty():
		return null
	var path: String = v[_rng.randi() % v.size()]
	return load(path)

func has_sound(sound: String) -> bool:
	return _variants.has(sound)

func play_3d(sound: String, pos: Vector3, volume_db := 0.0, pitch_var := 0.08, pitch := 1.0) -> void:
	var s := _stream(sound)
	if s == null:
		return
	var p := _pool3d[_next3d]
	_next3d = (_next3d + 1) % _pool3d.size()
	p.stream = s
	p.global_position = pos
	p.volume_db = volume_db
	p.pitch_scale = pitch * (1.0 + _rng.randf_range(-pitch_var, pitch_var))
	p.play()

func play_2d(sound: String, volume_db := 0.0, pitch_var := 0.05, bus := "SFX") -> void:
	var s := _stream(sound)
	if s == null:
		return
	var p := _pool2d[_next2d]
	_next2d = (_next2d + 1) % _pool2d.size()
	p.stream = s
	p.bus = bus
	p.volume_db = volume_db
	p.pitch_scale = 1.0 + _rng.randf_range(-pitch_var, pitch_var)
	p.play()
