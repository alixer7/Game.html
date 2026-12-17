class_name CharacterCache
extends RefCounted
## Cache of generated character meshes (keyed by role + seed + LOD) so crowds
## re-use identical meshes and generation cost is paid only once per look.
## Thread-safe: crowd spawners may pre-build looks on a worker thread.

static var _meshes := {}
static var _lock := Mutex.new()

static func key(look: Dictionary, lod: int) -> String:
	return "%s:%d:%d" % [look.get("role", "x"), int(look.get("seed", 0)), lod]

static func mesh(look: Dictionary, rig: HumanoidRig, lod := 0) -> ArrayMesh:
	var k := key(look, lod)
	_lock.lock()
	var m: ArrayMesh = _meshes.get(k)
	_lock.unlock()
	if m:
		return m
	m = HumanoidBuilder.build(rig, look, lod)
	_lock.lock()
	_meshes[k] = m
	_lock.unlock()
	return m

static func has(look: Dictionary, lod: int) -> bool:
	_lock.lock()
	var r := _meshes.has(key(look, lod))
	_lock.unlock()
	return r

static func clear() -> void:
	_lock.lock()
	_meshes.clear()
	_lock.unlock()
