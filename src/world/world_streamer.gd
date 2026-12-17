class_name WorldStreamer
extends Node3D
## Streams the world around a focus node with no loading screens:
##   * full-detail chunks (terrain 2 m, architecture LOD0, details, props, collision) near,
##   * silhouette chunks (terrain 4 m, architecture LOD1, big vegetation) further out,
##   * a whole-world low-resolution terrain + sea + river beyond that.
## Chunk content is built on WorkerThreadPool threads and committed on the main
## thread under a per-frame time budget.

const D = preload("res://src/world/world_def.gd")

signal chunk_ready(key: Vector2i, lod: int)

@export var focus: Node3D
var r_near := 110.0        # LOD0 radius (chunk centre distance)
var r_terrain := 300.0     # streamed terrain radius (beyond: far mesh)
var r_content := 760.0     # LOD1 content radius (only chunks with buildings / big props)
var r_collision := 110.0
var max_tasks := 3
var budget_ms := 4.0

var layout: CityLayout
var chunks := {}           # key -> ChunkState dict
var _tasks := {}           # key -> [task_id, lod, result holder]
var _ready_q: Array = []   # results waiting to be committed
var _mutex := Mutex.new()
var _last_center := Vector2(INF, INF)
var _want := {}            # key -> lod
var far_mi: MeshInstance3D
var water_root: Node3D
var _space: RID
var stats := {"built": 0, "build_ms": 0.0, "commit_ms": 0.0}

func setup(p_layout: CityLayout) -> void:
	layout = p_layout
	ChunkBuilder.layout = layout
	_space = get_world_3d().space
	# far terrain
	far_mi = MeshInstance3D.new()
	far_mi.name = "FarTerrain"
	var fm := Terrain.far_mesh(4)
	var mat := ShaderMaterial.new()
	mat.shader = load("res://shaders/terrain_far.gdshader")
	mat.set_shader_parameter("clay_noise", Assets.clay_noise)
	mat.set_shader_parameter("fine_scale", 1.3)
	mat.set_shader_parameter("coarse_scale", 0.11)
	mat.set_shader_parameter("bump_coarse", 0.03)
	mat.set_shader_parameter("macro_var", 0.12)
	mat.set_shader_parameter("sink_radius", r_terrain - 70.0)
	fm.surface_set_material(0, mat)
	far_mi.mesh = fm
	far_mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(far_mi)
	# water
	water_root = Node3D.new()
	water_root.name = "Water"
	add_child(water_root)
	for m: Mesh in [WaterBuilder.sea_mesh(), WaterBuilder.river_mesh(), WaterBuilder.waterfall_mesh()]:
		var wi := MeshInstance3D.new()
		wi.mesh = m
		wi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		water_root.add_child(wi)

func center() -> Vector2:
	if focus == null:
		return Vector2.ZERO
	var p := focus.global_position
	return Vector2(p.x, p.z)

func _process(_dt: float) -> void:
	if layout == null:
		return
	var c := center()
	RenderingServer.global_shader_parameter_set("player_world_pos", Vector3(c.x, 0, c.y))
	if c.distance_to(_last_center) > 6.0:
		_last_center = c
		_update_wanted(c)
	_schedule(c)
	_collect()
	_commit()

func _chunk_center(k: Vector2i) -> Vector2:
	return Vector2((k.x + 0.5) * D.CHUNK, (k.y + 0.5) * D.CHUNK)

func _update_wanted(c: Vector2) -> void:
	_want.clear()
	var r := int(ceil(r_content / D.CHUNK)) + 1
	var ck := D.chunk_of(c)
	for dx in range(-r, r + 1):
		for dz in range(-r, r + 1):
			var k := ck + Vector2i(dx, dz)
			if absf(k.x * D.CHUNK) > D.HALF + D.CHUNK or absf(k.y * D.CHUNK) > D.HALF + D.CHUNK:
				continue
			if k.x < -16 or k.x > 15 or k.y < -16 or k.y > 15:
				continue
			var d := _chunk_center(k).distance_to(c)
			if d < r_near:
				_want[k] = 0
			elif d < r_terrain:
				_want[k] = 1
			elif d < r_content and layout.chunks.has(k):
				_want[k] = 2      # content only, no terrain mesh
	# unload chunks no longer wanted
	for k in chunks.keys():
		if not _want.has(k):
			_unload(k)

func _schedule(c: Vector2) -> void:
	if _tasks.size() >= max_tasks:
		return
	# nearest first
	var todo := []
	for k: Vector2i in _want:
		var lod: int = _want[k]
		var st: Dictionary = chunks.get(k, {})
		if st.get("lod", -1) == lod or _tasks.has(k):
			continue
		todo.append([_chunk_center(k).distance_squared_to(c), k, lod])
	if todo.is_empty():
		return
	todo.sort_custom(func(a: Array, b: Array) -> bool: return a[0] < b[0])
	for item in todo:
		if _tasks.size() >= max_tasks:
			break
		var k: Vector2i = item[1]
		var lod: int = item[2]
		var holder := {"key": k, "lod": lod}
		var id := WorkerThreadPool.add_task(_build_task.bind(holder), false, "chunk")
		_tasks[k] = [id, lod, holder]

func _build_task(holder: Dictionary) -> void:
	var t0 := Time.get_ticks_usec()
	var lod: int = holder.lod
	var res := ChunkBuilder.build(holder.key, lod, lod < 2)
	res.want_lod = lod
	res.ms = (Time.get_ticks_usec() - t0) / 1000.0
	_mutex.lock()
	holder.result = res
	_mutex.unlock()

func _collect() -> void:
	for k in _tasks.keys():
		var t: Array = _tasks[k]
		if WorkerThreadPool.is_task_completed(t[0]):
			WorkerThreadPool.wait_for_task_completion(t[0])
			_tasks.erase(k)
			var holder: Dictionary = t[2]
			if holder.has("result"):
				_ready_q.append(holder.result)

func _commit() -> void:
	var t0 := Time.get_ticks_usec()
	_ready_q.sort_custom(func(a: Dictionary, b: Dictionary) -> bool: return _chunk_center(a.key).distance_squared_to(_last_center) < _chunk_center(b.key).distance_squared_to(_last_center))
	while not _ready_q.is_empty():
		if (Time.get_ticks_usec() - t0) / 1000.0 > budget_ms:
			break
		var res: Dictionary = _ready_q.pop_front()
		var k: Vector2i = res.key
		if _want.get(k, -1) != res.want_lod:
			continue        # stale
		_apply(res)
		stats.built += 1
		stats.build_ms += float(res.ms)
	stats.commit_ms = (Time.get_ticks_usec() - t0) / 1000.0

func _apply(res: Dictionary) -> void:
	var k: Vector2i = res.key
	_unload(k)
	var root := Node3D.new()
	root.name = "C%d_%d" % [k.x, k.y]
	add_child(root)
	var st := {"lod": res.want_lod, "node": root, "body": RID(), "shapes": []}
	var lod: int = res.lod
	if res.has("terrain"):
		var ti := MeshInstance3D.new()
		ti.mesh = res.terrain
		ti.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		root.add_child(ti)
	if res.has("body"):
		var bi := MeshInstance3D.new()
		bi.mesh = res.body
		bi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_ON if lod == 0 else GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		root.add_child(bi)
	if res.has("water"):
		var wi := MeshInstance3D.new()
		wi.mesh = res.water
		wi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		root.add_child(wi)
	if res.has("detail"):
		var di := MeshInstance3D.new()
		di.mesh = res.detail
		di.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		di.visibility_range_end = 130.0
		root.add_child(di)
	var inst: Dictionary = res.get("inst", {})
	for kind: String in inst:
		var xfs: Array = inst[kind]
		if xfs.is_empty():
			continue
		var mm := MultiMesh.new()
		mm.transform_format = MultiMesh.TRANSFORM_3D
		mm.mesh = PropKit.mesh(kind, mini(lod, 1))
		mm.instance_count = xfs.size()
		for i in xfs.size():
			mm.set_instance_transform(i, xfs[i])
		var mi := MultiMeshInstance3D.new()
		mi.multimesh = mm
		var shadow: bool = PropKit.SHADOW.get(kind, false) and lod == 0
		mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_ON if shadow else GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		if lod == 0 and PropKit.RANGE.has(kind):
			mi.visibility_range_end = PropKit.RANGE[kind]
		root.add_child(mi)
	if res.has("col") and _chunk_center(k).distance_to(_last_center) < r_collision + D.CHUNK:
		_make_collision(st, res)
	chunks[k] = st
	chunk_ready.emit(k, res.want_lod)

func _make_collision(st: Dictionary, res: Dictionary) -> void:
	var ps := PhysicsServer3D
	var body := ps.body_create()
	ps.body_set_mode(body, PhysicsServer3D.BODY_MODE_STATIC)
	ps.body_set_collision_layer(body, 1)
	ps.body_set_collision_mask(body, 0)
	var shapes: Array = []
	var k: Vector2i = res.key
	if res.has("hshape"):
		var hs: HeightMapShape3D = res.hshape
		st.hshape = hs
		var c := Vector3((k.x + 0.5) * D.CHUNK, 0, (k.y + 0.5) * D.CHUNK)
		ps.body_add_shape(body, hs.get_rid(), Transform3D(Basis.IDENTITY.scaled(Vector3(D.RES, D.RES, D.RES)), c))
	var col: Dictionary = res.col
	for b in col.box:
		var sh := ps.box_shape_create()
		ps.shape_set_data(sh, (b[1] as Vector3) * 0.5)
		ps.body_add_shape(body, sh, b[0])
		shapes.append(sh)
	for c in col.cyl:
		var sh := ps.cylinder_shape_create()
		ps.shape_set_data(sh, {"radius": c[1], "height": c[2]})
		ps.body_add_shape(body, sh, c[0])
		shapes.append(sh)
	ps.body_set_space(body, _space)
	st.body = body
	st.shapes = shapes

func _unload(k: Vector2i) -> void:
	if not chunks.has(k):
		return
	var st: Dictionary = chunks[k]
	if st.body.is_valid():
		PhysicsServer3D.free_rid(st.body)
	for sh: RID in st.shapes:
		PhysicsServer3D.free_rid(sh)
	(st.node as Node).queue_free()
	chunks.erase(k)

func pending() -> int:
	return _tasks.size() + _ready_q.size()

func is_settled() -> bool:
	if _tasks.size() > 0 or _ready_q.size() > 0:
		return false
	for k: Vector2i in _want:
		if not chunks.has(k) or chunks[k].lod != _want[k]:
			return false
	return true

func near_ready(pos: Vector2, radius: float) -> bool:
	## True once every chunk around pos is committed at full detail (with collision).
	if _want.is_empty():
		return false
	for k: Vector2i in _want:
		if _want[k] != 0 or _chunk_center(k).distance_to(pos) > radius:
			continue
		if not chunks.has(k) or chunks[k].lod != 0:
			return false
	return true

func progress() -> float:
	if _want.is_empty():
		return 0.0
	var done := 0
	for k: Vector2i in _want:
		if chunks.has(k) and chunks[k].lod == _want[k]:
			done += 1
	return float(done) / _want.size()

func _exit_tree() -> void:
	for k in chunks.keys():
		_unload(k)
	for k in _tasks:
		WorkerThreadPool.wait_for_task_completion(_tasks[k][0])
