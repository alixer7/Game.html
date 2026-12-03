class_name Indicators
extends Node3D
## On-pitch helpers for the human player:
##  - a small marker floating above the controlled player's head
##  - a ring at his feet and an arrow in front of it pointing where the analog
##    stick points (length follows how far the stick is pushed)
##  - while a pass is charged: a highlight under the team-mate being aimed at and
##    a faint guide on the grass to where the ball will go with the current
##    aim and gauge (passing is manual, so the player needs to see his aim)

const MARKER_COLOR := Color(1.0, 0.84, 0.05)
const OUTLINE_COLOR := Color(0.05, 0.05, 0.06, 0.95)
const ARROW_COLOR := Color(1.0, 0.86, 0.1, 0.92)
const RECEIVER_COLOR := Color(1.0, 1.0, 1.0, 0.85)

var m: Match
var human: HumanController
var marker: Node3D
var ring: MeshInstance3D
var arrow: MeshInstance3D
var recv_ring: MeshInstance3D
var guide: MeshInstance3D
var guide_end: MeshInstance3D
var _t := 0.0
var _arrow_len := 0.0
var _arrow_yaw := 0.0
var _last_player = null


func setup(p_match: Match, p_human: HumanController) -> void:
	m = p_match
	human = p_human
	# follows the rendered (interpolated) players every frame
	physics_interpolation_mode = Node.PHYSICS_INTERPOLATION_MODE_OFF
	marker = Node3D.new()
	add_child(marker)
	var outline := MeshInstance3D.new()
	outline.mesh = _triangle_mesh(0.46, 0.4)
	outline.material_override = _mat(OUTLINE_COLOR, true, 10)
	marker.add_child(outline)
	var tri := MeshInstance3D.new()
	tri.mesh = _triangle_mesh(0.34, 0.29)
	tri.material_override = _mat(MARKER_COLOR, true, 11)
	tri.position = Vector3(0.0, 0.035, 0.002)
	marker.add_child(tri)
	ring = MeshInstance3D.new()
	ring.mesh = _ring_mesh(0.56, 0.68, 48)
	ring.material_override = _mat(Color(MARKER_COLOR, 0.85), false, 2)
	add_child(ring)
	arrow = MeshInstance3D.new()
	arrow.mesh = _arrow_mesh()
	arrow.material_override = _mat(ARROW_COLOR, false, 3)
	add_child(arrow)
	recv_ring = MeshInstance3D.new()
	recv_ring.mesh = _ring_mesh(0.5, 0.58, 40)
	recv_ring.material_override = _mat(RECEIVER_COLOR, false, 2)
	add_child(recv_ring)
	recv_ring.visible = false
	guide = MeshInstance3D.new()
	guide.mesh = _dash_mesh()
	guide.material_override = _mat(Color(1.0, 1.0, 1.0, 0.42), false, 1)
	add_child(guide)
	guide.visible = false
	guide_end = MeshInstance3D.new()
	guide_end.mesh = _ring_mesh(0.3, 0.4, 32)
	guide_end.material_override = _mat(Color(1.0, 0.86, 0.1, 0.8), false, 2)
	add_child(guide_end)
	guide_end.visible = false
	for n in [outline, tri, ring, arrow, recv_ring, guide, guide_end]:
		(n as GeometryInstance3D).cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF


func _process(delta: float) -> void:
	_t += delta
	var p: Footballer = human.player if human != null else null
	var show := p != null and is_instance_valid(p) and m.phase not in [Match.Phase.HALF_TIME, Match.Phase.FULL_TIME]
	marker.visible = show
	ring.visible = show
	if not show:
		arrow.visible = false
		recv_ring.visible = false
		guide.visible = false
		guide_end.visible = false
		return
	var pos := p.get_global_transform_interpolated().origin
	if p != _last_player:
		_last_player = p
		_arrow_len = 0.0
	# marker above the head (bobbing gently), same size on screen at any distance
	marker.global_position = pos + Vector3(0.0, 2.32 + sin(_t * 4.0) * 0.05, 0.0)
	var cam := get_viewport().get_camera_3d()
	if cam != null:
		var dist := cam.global_position.distance_to(marker.global_position)
		var sc := clampf(dist / 42.0, 0.55, 2.4)
		marker.scale = Vector3(sc, sc, sc)
	ring.global_position = Vector3(pos.x, 0.03, pos.z)
	# analog arrow: follows the stick, not the player's facing
	var want := human.move_mag if human.move_dir != Vector3.ZERO and m.phase == Match.Phase.PLAYING else 0.0
	_arrow_len = lerpf(_arrow_len, want, clampf(delta * 18.0, 0.0, 1.0))
	if human.move_dir != Vector3.ZERO:
		var yaw := atan2(human.move_dir.x, human.move_dir.z)
		_arrow_yaw = lerp_angle(_arrow_yaw, yaw, clampf(delta * 25.0, 0.0, 1.0))
	arrow.visible = _arrow_len > 0.06
	if arrow.visible:
		var s := 0.55 + 0.45 * _arrow_len
		arrow.global_transform = Transform3D(Basis(Vector3.UP, _arrow_yaw).scaled(Vector3(1.0, 1.0, s)), Vector3(pos.x, 0.035, pos.z))
	# pass preview while a pass is charged: the team-mate aimed at and the guide
	var rv = human.aim.get("receiver") if not human.aim.is_empty() else null
	guide.visible = not human.aim.is_empty()
	guide_end.visible = guide.visible
	if guide.visible:
		var tg: Vector3 = human.aim["target"]
		var from := m.ball.get_global_transform_interpolated().origin
		var d := Vector3(tg.x - from.x, 0.0, tg.z - from.z)
		var len := maxf(d.length(), 0.01)
		guide.global_transform = Transform3D(Basis(Vector3.UP, atan2(d.x, d.z)).scaled(Vector3(1.0, 1.0, len)), Vector3(from.x, 0.025, from.z))
		guide_end.global_position = Vector3(tg.x, 0.03, tg.z)
	recv_ring.visible = rv != null
	if rv != null:
		var rp: Vector3 = rv.get_global_transform_interpolated().origin
		recv_ring.global_position = Vector3(rp.x, 0.03, rp.z)
		var pulse := 1.0 + sin(_t * 9.0) * 0.08
		recv_ring.scale = Vector3(pulse, 1.0, pulse)


func _mat(c: Color, billboard: bool, priority: int) -> StandardMaterial3D:
	var mt := StandardMaterial3D.new()
	mt.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mt.albedo_color = c
	mt.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
	mt.cull_mode = BaseMaterial3D.CULL_DISABLED
	mt.render_priority = priority
	if billboard:
		mt.billboard_mode = BaseMaterial3D.BILLBOARD_FIXED_Y
		mt.no_depth_test = true
	return mt


## downward pointing triangle in the XY plane (billboarded), tip at the origin
static func _triangle_mesh(w: float, h: float) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	st.add_vertex(Vector3(-w * 0.5, h, 0.0))
	st.add_vertex(Vector3(w * 0.5, h, 0.0))
	st.add_vertex(Vector3(0.0, 0.0, 0.0))
	return st.commit()


## flat ring on the ground (XZ plane)
static func _ring_mesh(r0: float, r1: float, seg: int) -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	for i in seg:
		var a0 := TAU * float(i) / float(seg)
		var a1 := TAU * float(i + 1) / float(seg)
		var p0 := Vector3(cos(a0), 0.0, sin(a0))
		var p1 := Vector3(cos(a1), 0.0, sin(a1))
		st.add_vertex(p0 * r0)
		st.add_vertex(p0 * r1)
		st.add_vertex(p1 * r1)
		st.add_vertex(p0 * r0)
		st.add_vertex(p1 * r1)
		st.add_vertex(p1 * r0)
	return st.commit()


## dashed line on the ground along local +Z from 0 to 1 (scaled to the length)
static func _dash_mesh() -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var hw := 0.06
	var n := 24
	for i in n:
		var z0 := (float(i) + 0.15) / float(n)
		var z1 := (float(i) + 0.65) / float(n)
		st.add_vertex(Vector3(-hw, 0.0, z0))
		st.add_vertex(Vector3(hw, 0.0, z0))
		st.add_vertex(Vector3(hw, 0.0, z1))
		st.add_vertex(Vector3(-hw, 0.0, z0))
		st.add_vertex(Vector3(hw, 0.0, z1))
		st.add_vertex(Vector3(-hw, 0.0, z1))
	return st.commit()


## arrow lying on the ground pointing along local +Z, starting just outside the ring
static func _arrow_mesh() -> ArrayMesh:
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var z0 := 0.78
	var z1 := 1.5
	var z2 := 1.95
	var hw := 0.075
	var hh := 0.24
	# shaft
	st.add_vertex(Vector3(-hw, 0.0, z0))
	st.add_vertex(Vector3(hw, 0.0, z0))
	st.add_vertex(Vector3(hw, 0.0, z1))
	st.add_vertex(Vector3(-hw, 0.0, z0))
	st.add_vertex(Vector3(hw, 0.0, z1))
	st.add_vertex(Vector3(-hw, 0.0, z1))
	# head
	st.add_vertex(Vector3(-hh, 0.0, z1))
	st.add_vertex(Vector3(hh, 0.0, z1))
	st.add_vertex(Vector3(0.0, 0.0, z2))
	return st.commit()
