extends Node
## Persistent player settings: graphics quality, controls, camera, audio and
## accessibility. Stored in user://settings.cfg.

const PATH := "user://settings.cfg"

const QUALITY_PRESETS := {
	"low": {
		"render_scale": 0.62, "msaa": 0, "shadow_size": 1024, "shadow_distance": 45.0,
		"view_distance": 190.0, "npc_density": 0.45, "detail_distance": 60.0,
		"glow": false, "fps_cap": 30, "foliage_density": 0.5, "lantern_lights": 2,
	},
	"medium": {
		"render_scale": 0.75, "msaa": 0, "shadow_size": 2048, "shadow_distance": 60.0,
		"view_distance": 260.0, "npc_density": 0.7, "detail_distance": 90.0,
		"glow": true, "fps_cap": 60, "foliage_density": 0.75, "lantern_lights": 4,
	},
	"high": {
		"render_scale": 0.85, "msaa": 1, "shadow_size": 2048, "shadow_distance": 80.0,
		"view_distance": 360.0, "npc_density": 0.9, "detail_distance": 120.0,
		"glow": true, "fps_cap": 60, "foliage_density": 1.0, "lantern_lights": 6,
	},
	"ultra": {
		"render_scale": 1.0, "msaa": 1, "shadow_size": 4096, "shadow_distance": 100.0,
		"view_distance": 480.0, "npc_density": 1.0, "detail_distance": 150.0,
		"glow": true, "fps_cap": 60, "foliage_density": 1.0, "lantern_lights": 8,
	},
}

var data := {
	"quality": "high",
	"camera_sensitivity": 1.0,
	"camera_invert_y": false,
	"camera_distance": 1.0,
	"combat_assist": 0.5,          # 0 = none, 1 = strong aim/target assist
	"auto_lock": true,
	"vibration": true,
	"show_fps": false,
	"master_volume": 0.9,
	"music_volume": 0.7,
	"sfx_volume": 0.9,
	"ambience_volume": 0.8,
	"ui_opacity": 0.75,
	"ui_scale": 1.0,
	"button_layout": {},           # control_id -> {pos: Vector2 (normalized), scale: float}
	"left_handed": false,
	"subtitles": true,
	"force_touch_ui": false,
}

func _ready() -> void:
	process_mode = Node.PROCESS_MODE_ALWAYS
	load_settings()

func get_value(key: String, default_value: Variant = null) -> Variant:
	return data.get(key, default_value)

func set_value(key: String, value: Variant, save := true) -> void:
	data[key] = value
	if save:
		save_settings()
	Events.settings_changed.emit()

func quality() -> Dictionary:
	return QUALITY_PRESETS.get(data.quality, QUALITY_PRESETS.high)

func q(key: String) -> Variant:
	return quality().get(key)

func load_settings() -> void:
	var cfg := ConfigFile.new()
	if cfg.load(PATH) != OK:
		_pick_default_quality()
		return
	for k in data.keys():
		if cfg.has_section_key("s", k):
			data[k] = cfg.get_value("s", k)

func save_settings() -> void:
	var cfg := ConfigFile.new()
	for k in data.keys():
		cfg.set_value("s", k, data[k])
	cfg.save(PATH)

func _pick_default_quality() -> void:
	# Pick a sensible default based on the GPU name (flagship Adreno 7xx/8xx -> high).
	var gpu := RenderingServer.get_video_adapter_name().to_lower()
	if OS.has_feature("mobile"):
		if gpu.contains("adreno") and (gpu.contains("7") or gpu.contains("8")):
			data.quality = "high"
		elif gpu.contains("mali-g7") or gpu.contains("xclipse") or gpu.contains("immortalis"):
			data.quality = "high"
		else:
			data.quality = "medium"
	else:
		data.quality = "high"

func apply_viewport(vp: Viewport) -> void:
	var qd := quality()
	vp.scaling_3d_mode = Viewport.SCALING_3D_MODE_FSR if qd.render_scale < 0.99 else Viewport.SCALING_3D_MODE_BILINEAR
	vp.scaling_3d_scale = qd.render_scale
	vp.msaa_3d = Viewport.MSAA_2X if qd.msaa == 1 else Viewport.MSAA_DISABLED
	vp.mesh_lod_threshold = 1.5 if data.quality != "low" else 4.0
	RenderingServer.directional_shadow_atlas_set_size(qd.shadow_size, true)
	Engine.max_fps = qd.fps_cap
