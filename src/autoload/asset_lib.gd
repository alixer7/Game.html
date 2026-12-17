extends Node
## Shared materials, procedural textures and the (baked or runtime-generated)
## mesh library. Every clay object in the game uses a handful of materials so the
## renderer can batch aggressively.

const BAKED_DIR := "res://generated/meshes/"

var clay_noise: NoiseTexture3D
var cloud_tex_a: NoiseTexture2D
var cloud_tex_b: NoiseTexture2D
var water_noise: NoiseTexture2D
var mat_clay: ShaderMaterial          # static clay (world-space detail)
var mat_clay_double: ShaderMaterial   # leaves / fabrics
var mat_skinned: ShaderMaterial       # characters & animals (rest-space detail)
var mat_skinned_double: ShaderMaterial
var mat_metal: ShaderMaterial         # swords, helmets (glossier skinned)
var mat_terrain: ShaderMaterial       # streamed terrain chunks
var mat_water_still: ShaderMaterial   # fountains, wells, ponds
var mat_water_flow: ShaderMaterial    # canal / river (UV = flow)
var mat_sea: ShaderMaterial           # sea with swell + shore foam
var mat_waterfall: ShaderMaterial
var _mesh_cache := {}
var _builders := {}                   # name -> Callable returning Mesh
var _lock := Mutex.new()

func _init() -> void:
	_make_textures()
	_make_materials()

func _make_textures() -> void:
	var n := FastNoiseLite.new()
	n.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
	n.frequency = 0.09
	n.fractal_type = FastNoiseLite.FRACTAL_FBM
	n.fractal_octaves = 3
	n.seed = 21
	clay_noise = NoiseTexture3D.new()
	clay_noise.width = 64
	clay_noise.height = 64
	clay_noise.depth = 64
	clay_noise.seamless = true
	clay_noise.noise = n

	var c1 := FastNoiseLite.new()
	c1.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
	c1.frequency = 0.006
	c1.fractal_type = FastNoiseLite.FRACTAL_FBM
	c1.fractal_octaves = 5
	c1.seed = 5
	cloud_tex_a = NoiseTexture2D.new()
	cloud_tex_a.width = 512
	cloud_tex_a.height = 512
	cloud_tex_a.seamless = true
	cloud_tex_a.generate_mipmaps = true
	cloud_tex_a.noise = c1
	var c2 := FastNoiseLite.new()
	c2.noise_type = FastNoiseLite.TYPE_CELLULAR
	c2.cellular_return_type = FastNoiseLite.RETURN_DISTANCE
	c2.frequency = 0.02
	c2.fractal_type = FastNoiseLite.FRACTAL_FBM
	c2.fractal_octaves = 3
	c2.seed = 9
	cloud_tex_b = NoiseTexture2D.new()
	cloud_tex_b.width = 256
	cloud_tex_b.height = 256
	cloud_tex_b.seamless = true
	cloud_tex_b.invert = true
	cloud_tex_b.generate_mipmaps = true
	cloud_tex_b.noise = c2

	var w := FastNoiseLite.new()
	w.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
	w.frequency = 0.03
	w.fractal_type = FastNoiseLite.FRACTAL_FBM
	w.fractal_octaves = 4
	water_noise = NoiseTexture2D.new()
	water_noise.width = 256
	water_noise.height = 256
	water_noise.seamless = true
	water_noise.as_normal_map = true
	water_noise.bump_strength = 6.0
	water_noise.generate_mipmaps = true
	water_noise.noise = w

func _make_materials() -> void:
	var sh: Shader = load("res://shaders/clay.gdshader")
	var shd: Shader = load("res://shaders/clay_double.gdshader")
	mat_clay = ShaderMaterial.new()
	mat_clay.shader = sh
	mat_clay.set_shader_parameter("clay_noise", clay_noise)
	mat_clay_double = ShaderMaterial.new()
	mat_clay_double.shader = shd
	mat_clay_double.set_shader_parameter("clay_noise", clay_noise)
	mat_clay_double.set_shader_parameter("bump_coarse", 0.004)
	mat_skinned = ShaderMaterial.new()
	mat_skinned.shader = sh
	mat_skinned.set_shader_parameter("clay_noise", clay_noise)
	mat_skinned.set_shader_parameter("skinned_rest", true)
	mat_skinned.set_shader_parameter("fine_scale", 3.4)
	mat_skinned.set_shader_parameter("coarse_scale", 0.9)
	mat_skinned.set_shader_parameter("bump_coarse", 0.0035)
	mat_skinned.set_shader_parameter("bump_fine", 0.0012)
	mat_skinned.set_shader_parameter("rim_amount", 0.22)
	mat_skinned.set_shader_parameter("detail_fade", 18.0)
	mat_skinned_double = ShaderMaterial.new()
	mat_skinned_double.shader = shd
	mat_skinned_double.set_shader_parameter("clay_noise", clay_noise)
	mat_skinned_double.set_shader_parameter("skinned_rest", true)
	mat_skinned_double.set_shader_parameter("bump_coarse", 0.002)
	mat_metal = mat_skinned
	mat_terrain = ShaderMaterial.new()
	mat_terrain.shader = sh
	mat_terrain.set_shader_parameter("clay_noise", clay_noise)
	mat_terrain.set_shader_parameter("fine_scale", 1.3)
	mat_terrain.set_shader_parameter("coarse_scale", 0.11)
	mat_terrain.set_shader_parameter("bump_coarse", 0.03)
	mat_terrain.set_shader_parameter("bump_fine", 0.004)
	mat_terrain.set_shader_parameter("macro_var", 0.12)
	mat_terrain.set_shader_parameter("detail_fade", 60.0)
	mat_terrain.set_shader_parameter("rim_amount", 0.05)
	var wsh: Shader = load("res://shaders/water.gdshader")
	mat_water_still = ShaderMaterial.new()
	mat_water_still.shader = wsh
	mat_water_still.set_shader_parameter("normal_tex", water_noise)
	mat_water_still.set_shader_parameter("tiling", 0.35)
	mat_water_still.set_shader_parameter("normal_depth", 0.35)
	mat_water_flow = ShaderMaterial.new()
	mat_water_flow.shader = wsh
	mat_water_flow.set_shader_parameter("normal_tex", water_noise)
	mat_water_flow.set_shader_parameter("tiling", 0.09)
	mat_water_flow.set_shader_parameter("shore_foam", 0.35)
	mat_sea = ShaderMaterial.new()
	mat_sea.shader = wsh
	mat_sea.set_shader_parameter("normal_tex", water_noise)
	mat_sea.set_shader_parameter("tiling", 0.025)
	mat_sea.set_shader_parameter("swell", 0.35)
	mat_sea.set_shader_parameter("shore_foam", 0.9)
	mat_sea.set_shader_parameter("deep_color", Color(0.04, 0.2, 0.32))
	mat_sea.set_shader_parameter("shallow_color", Color(0.2, 0.58, 0.6))
	mat_waterfall = ShaderMaterial.new()
	mat_waterfall.shader = load("res://shaders/waterfall.gdshader")
	mat_waterfall.set_shader_parameter("noise_tex", cloud_tex_a)

func wait_textures() -> void:
	## Await asynchronous noise texture generation (for screenshots/tests).
	for t in [clay_noise, cloud_tex_a, cloud_tex_b, water_noise]:
		var tries := 0
		while tries < 200:
			var ok := false
			if t is NoiseTexture3D:
				ok = not (t as NoiseTexture3D).get_data().is_empty()
			elif t is NoiseTexture2D:
				ok = (t as NoiseTexture2D).get_image() != null
			if ok:
				break
			tries += 1
			await get_tree().process_frame

# -----------------------------------------------------------------------------
# Mesh library
# -----------------------------------------------------------------------------
func register_builder(mesh_name: String, fn: Callable) -> void:
	_builders[mesh_name] = fn

func has_mesh(mesh_name: String) -> bool:
	return _mesh_cache.has(mesh_name) or _builders.has(mesh_name) or ResourceLoader.exists(BAKED_DIR + mesh_name + ".res")

func get_mesh(mesh_name: String) -> Mesh:
	_lock.lock()
	var m: Mesh = _mesh_cache.get(mesh_name)
	_lock.unlock()
	if m:
		return m
	var path := BAKED_DIR + mesh_name + ".res"
	if ResourceLoader.exists(path):
		m = load(path)
	elif _builders.has(mesh_name):
		m = _builders[mesh_name].call()
	else:
		push_warning("Mesh not found: " + mesh_name)
		m = BoxMesh.new()
	if m and m.get_surface_count() > 0 and m is ArrayMesh:
		for s in m.get_surface_count():
			if m.surface_get_material(s) == null:
				m.surface_set_material(s, mat_clay)
	_lock.lock()
	_mesh_cache[mesh_name] = m
	_lock.unlock()
	return m

func put_mesh(mesh_name: String, m: Mesh) -> void:
	_lock.lock()
	_mesh_cache[mesh_name] = m
	_lock.unlock()

func builder_names() -> Array:
	return _builders.keys()

func clay_mesh_to_mesh(cm: ClayMesh, double_sided := false) -> ArrayMesh:
	var m := cm.commit()
	if m.get_surface_count() > 0:
		m.surface_set_material(0, mat_clay_double if double_sided else mat_clay)
	return m
