class_name SwordTrail
extends MeshInstance3D
## Fading ribbon behind the blade during the active part of a swing.
## Samples (base, tip) every physics frame while `active`, keeps a short history
## and rebuilds a triangle strip with an ImmediateMesh (cheap: <= 2*N vertices).

const N := 7
var fighter: Fighter
var _hist: Array = []              # [base, tip, age]
var _im := ImmediateMesh.new()
var _mat := StandardMaterial3D.new()

func _ready() -> void:
	top_level = true
	mesh = _im
	cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	_mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	_mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	_mat.cull_mode = BaseMaterial3D.CULL_DISABLED
	_mat.vertex_color_use_as_albedo = true
	_mat.blend_mode = BaseMaterial3D.BLEND_MODE_ADD
	material_override = _mat
	global_transform = Transform3D.IDENTITY

func _physics_process(dt: float) -> void:
	if fighter == null or not is_instance_valid(fighter):
		return
	global_transform = Transform3D.IDENTITY
	var on := false
	if fighter.state == Fighter.S.ATTACK and fighter.move_name != "kick" and not fighter.move.is_empty():
		var w: Array = fighter.move.get("hit", [0.0, 0.0])
		var t := fighter.visual.action_t
		on = t >= float(w[0]) - 0.06 and t <= float(w[1]) + 0.02
	for h in _hist:
		h[2] += dt
	if on and fighter.visual.weapon_drawn:
		var seg := fighter.visual.blade_segment()
		var base: Vector3 = (seg[0] as Vector3).lerp(seg[1], 0.55)
		_hist.push_front([base, seg[1], 0.0])
		if _hist.size() > N:
			_hist.pop_back()
	_hist = _hist.filter(func(h: Array) -> bool: return h[2] < 0.12)
	_rebuild()

func _rebuild() -> void:
	_im.clear_surfaces()
	if _hist.size() < 2:
		return
	_im.surface_begin(Mesh.PRIMITIVE_TRIANGLE_STRIP)
	var n := _hist.size()
	for i in n:
		var h: Array = _hist[i]
		var a := (1.0 - float(i) / float(n - 1)) * (1.0 - clampf(float(h[2]) / 0.12, 0.0, 1.0))
		_im.surface_set_color(Color(1.0, 0.95, 0.85, 0.0))
		_im.surface_add_vertex(h[0])
		_im.surface_set_color(Color(1.0, 0.92, 0.78, 0.32 * a))
		_im.surface_add_vertex(h[1])
	_im.surface_end()
