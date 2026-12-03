class_name Stadium
extends Node3D
## Builds the pitch, goals (posts, crossbar, nets), corner flags, lighting and sky.
## Stands / crowd / boards are added by build_stands().

const PITCH_SHADER := preload("res://assets/shaders/pitch.gdshader")
const NET_SHADER := preload("res://assets/shaders/net.gdshader")

var net_materials: Array = []    # [left goal, right goal]
var _net_impact := [0.0, 0.0]
var sun: DirectionalLight3D
var env: WorldEnvironment
var bowl: StadiumBowl
var night := false


func build(p_night := false, quality := 1) -> void:
	night = p_night
	_build_ground()
	for side in [-1, 1]:
		_build_goal(side)
	_build_flags()
	_build_lighting(night, quality)


func _noise_tex(freq: float, as_normal := false, size := 512) -> NoiseTexture2D:
	var n := FastNoiseLite.new()
	n.noise_type = FastNoiseLite.TYPE_SIMPLEX_SMOOTH
	n.frequency = freq
	n.fractal_octaves = 4
	var t := NoiseTexture2D.new()
	t.width = size
	t.height = size
	t.seamless = true
	t.noise = n
	t.generate_mipmaps = true
	if as_normal:
		t.as_normal_map = true
		t.bump_strength = 6.0
	return t


func _build_ground() -> void:
	var mi := MeshInstance3D.new()
	mi.name = "Ground"
	var pm := PlaneMesh.new()
	pm.size = Vector2(Pitch.LENGTH + Pitch.RUNOFF_END * 2.0 + 30.0, Pitch.WIDTH + Pitch.RUNOFF_SIDE * 2.0 + 30.0)
	pm.subdivide_width = 8
	pm.subdivide_depth = 8
	mi.mesh = pm
	var mat := ShaderMaterial.new()
	mat.shader = PITCH_SHADER
	mat.set_shader_parameter("noise_tex", _noise_tex(0.012))
	mat.set_shader_parameter("noise_nrm", _noise_tex(0.05, true))
	mi.material_override = mat
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	add_child(mi)


func _white_mat() -> StandardMaterial3D:
	var m := StandardMaterial3D.new()
	m.albedo_color = Color(0.96, 0.96, 0.96)
	m.roughness = 0.35
	m.metallic_specular = 0.6
	return m


func _cyl(r: float, h: float, mat: Material) -> MeshInstance3D:
	var mi := MeshInstance3D.new()
	var cm := CylinderMesh.new()
	cm.top_radius = r
	cm.bottom_radius = r
	cm.height = h
	cm.radial_segments = 16
	cm.rings = 1
	mi.mesh = cm
	mi.material_override = mat
	return mi


func _quad(a: Vector3, b: Vector3, c: Vector3, d: Vector3, mat: Material) -> MeshInstance3D:
	# a-b-c-d counter clockwise; UV in metres (u along a->b, v along a->d)
	var st := SurfaceTool.new()
	st.begin(Mesh.PRIMITIVE_TRIANGLES)
	var u_len := a.distance_to(b)
	var v_len := a.distance_to(d)
	var n := (b - a).cross(d - a).normalized()
	# subdivide so the net can bulge
	var nu := maxi(2, int(u_len / 0.25))
	var nv := maxi(2, int(v_len / 0.25))
	for j in nv:
		for i in nu:
			var p00 := _bilerp(a, b, c, d, float(i) / nu, float(j) / nv)
			var p10 := _bilerp(a, b, c, d, float(i + 1) / nu, float(j) / nv)
			var p11 := _bilerp(a, b, c, d, float(i + 1) / nu, float(j + 1) / nv)
			var p01 := _bilerp(a, b, c, d, float(i) / nu, float(j + 1) / nv)
			var uv00 := Vector2(u_len * i / nu, v_len * j / nv)
			var uv10 := Vector2(u_len * (i + 1) / nu, v_len * j / nv)
			var uv11 := Vector2(u_len * (i + 1) / nu, v_len * (j + 1) / nv)
			var uv01 := Vector2(u_len * i / nu, v_len * (j + 1) / nv)
			for pr in [[p00, uv00], [p10, uv10], [p11, uv11], [p00, uv00], [p11, uv11], [p01, uv01]]:
				st.set_normal(n)
				st.set_uv(pr[1])
				st.add_vertex(pr[0])
	var mi := MeshInstance3D.new()
	mi.mesh = st.commit()
	mi.material_override = mat
	mi.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	return mi


static func _bilerp(a: Vector3, b: Vector3, c: Vector3, d: Vector3, u: float, v: float) -> Vector3:
	return a.lerp(b, u).lerp(d.lerp(c, u), v)


func _build_goal(side: int) -> void:
	var g := Node3D.new()
	g.name = "Goal_%s" % ("L" if side < 0 else "R")
	add_child(g)
	var gx: float = Pitch.HALF_LENGTH * side
	var hw := Pitch.GOAL_HALF_WIDTH
	var h := Pitch.GOAL_HEIGHT
	var r := Pitch.POST_RADIUS
	var wm := _white_mat()
	for z in [-hw, hw]:
		var post := _cyl(r, h + r, wm)
		post.position = Vector3(gx, (h + r) * 0.5, z)
		g.add_child(post)
	var bar := _cyl(r, hw * 2.0 + r * 2.0, wm)
	bar.rotation = Vector3(PI * 0.5, 0.0, 0.0)
	bar.position = Vector3(gx, h, 0.0)
	g.add_child(bar)
	# support frame behind the goal (thin, grey)
	var fm := StandardMaterial3D.new()
	fm.albedo_color = Color(0.75, 0.75, 0.78)
	fm.roughness = 0.5
	var depth := Pitch.GOAL_DEPTH
	var top_depth := 1.0
	var bx: float = gx + depth * side
	var tx: float = gx + top_depth * side
	for z in [-hw, hw]:
		var bar_top := _cyl(0.025, top_depth, fm)
		bar_top.rotation = Vector3(0.0, 0.0, PI * 0.5)
		bar_top.position = Vector3(gx + top_depth * 0.5 * side, h, z)
		g.add_child(bar_top)
		var slant_len := Vector2(depth - top_depth, h).length()
		var slant := _cyl(0.025, slant_len, fm)
		var ang := atan2(depth - top_depth, h)
		slant.rotation = Vector3(0.0, 0.0, -ang * side)
		slant.position = Vector3((tx + bx) * 0.5, h * 0.5, z)
		g.add_child(slant)
		var ground_bar := _cyl(0.025, depth, fm)
		ground_bar.rotation = Vector3(0.0, 0.0, PI * 0.5)
		ground_bar.position = Vector3(gx + depth * 0.5 * side, 0.025, z)
		g.add_child(ground_bar)
	var back_top := _cyl(0.025, hw * 2.0, fm)
	back_top.rotation = Vector3(PI * 0.5, 0.0, 0.0)
	back_top.position = Vector3(tx, h, 0.0)
	g.add_child(back_top)
	# nets
	var nm := ShaderMaterial.new()
	nm.shader = NET_SHADER
	nm.set_shader_parameter("impact_dir", Vector3(side, 0.0, 0.0))
	net_materials.append(nm)
	# back (slanted)
	g.add_child(_quad(Vector3(bx, 0.0, -hw), Vector3(bx, 0.0, hw), Vector3(tx, h, hw), Vector3(tx, h, -hw), nm))
	# roof
	g.add_child(_quad(Vector3(gx, h, -hw), Vector3(gx, h, hw), Vector3(tx, h, hw), Vector3(tx, h, -hw), nm))
	# sides
	for z in [-hw, hw]:
		g.add_child(_quad(Vector3(gx, 0.0, z), Vector3(bx, 0.0, z), Vector3(tx, h, z), Vector3(gx, h, z), nm))


func _build_flags() -> void:
	var pole_m := StandardMaterial3D.new()
	pole_m.albedo_color = Color(0.95, 0.95, 0.95)
	var flag_m := StandardMaterial3D.new()
	flag_m.albedo_color = Color(0.95, 0.85, 0.1)
	flag_m.cull_mode = BaseMaterial3D.CULL_DISABLED
	for sx in [-1, 1]:
		for sz in [-1, 1]:
			var p := Vector3(Pitch.HALF_LENGTH * sx, 0.0, Pitch.HALF_WIDTH * sz)
			var pole := _cyl(0.02, 1.5, pole_m)
			pole.position = p + Vector3(0.0, 0.75, 0.0)
			add_child(pole)
			var flag := MeshInstance3D.new()
			var qm := QuadMesh.new()
			qm.size = Vector2(0.4, 0.3)
			flag.mesh = qm
			flag.material_override = flag_m
			flag.position = p + Vector3(-0.2 * sx, 1.33, 0.0)
			add_child(flag)


## the stands, crowd, roof, floodlights and advertising boards
func build_stands(quality: int, cfg: Dictionary) -> void:
	bowl = StadiumBowl.new()
	bowl.name = "Bowl"
	add_child(bowl)
	bowl.build(quality, cfg, night)


func _build_lighting(p_night: bool, quality: int) -> void:
	sun = DirectionalLight3D.new()
	sun.name = "Sun"
	# at night the key light stands in for the floodlights: high, bright, neutral
	sun.light_energy = 1.15 if not p_night else 1.0
	sun.light_color = Color(1.0, 0.97, 0.92) if not p_night else Color(0.93, 0.96, 1.0)
	sun.rotation = Vector3(deg_to_rad(-52.0), deg_to_rad(-38.0), 0.0) if not p_night else Vector3(deg_to_rad(-68.0), deg_to_rad(-20.0), 0.0)
	sun.shadow_enabled = true
	sun.directional_shadow_mode = DirectionalLight3D.SHADOW_PARALLEL_2_SPLITS
	sun.directional_shadow_max_distance = 120.0 if quality > 0 else 70.0
	sun.shadow_blur = 1.0
	sun.light_angular_distance = 0.5
	add_child(sun)
	env = WorldEnvironment.new()
	var e := Environment.new()
	var sky := Sky.new()
	var sm := ProceduralSkyMaterial.new()
	if p_night:
		sm.sky_top_color = Color(0.02, 0.03, 0.08)
		sm.sky_horizon_color = Color(0.1, 0.12, 0.2)
		sm.ground_horizon_color = Color(0.1, 0.12, 0.2)
		sm.ground_bottom_color = Color(0.02, 0.02, 0.03)
		sm.sun_angle_max = 1.0
	else:
		sm.sky_top_color = Color(0.25, 0.45, 0.78)
		sm.sky_horizon_color = Color(0.68, 0.76, 0.86)
		sm.ground_horizon_color = Color(0.5, 0.55, 0.6)
		sm.ground_bottom_color = Color(0.25, 0.27, 0.3)
	sky.sky_material = sm
	e.background_mode = Environment.BG_SKY
	e.sky = sky
	e.ambient_light_source = Environment.AMBIENT_SOURCE_SKY
	e.ambient_light_energy = 0.9 if not p_night else 0.75
	e.reflected_light_source = Environment.REFLECTION_SOURCE_SKY
	e.tonemap_mode = Environment.TONE_MAPPER_FILMIC
	e.tonemap_exposure = 1.0
	e.glow_enabled = quality > 0
	e.glow_intensity = 0.35
	e.glow_bloom = 0.05
	e.adjustment_enabled = true
	e.adjustment_contrast = 1.06
	e.adjustment_saturation = 1.08
	env.environment = e
	add_child(env)


## ball hit the net: make it bulge for a moment
func net_impact(side: int, pos: Vector3, strength: float) -> void:
	var i := 0 if side < 0 else 1
	if i >= net_materials.size():
		return
	var m: ShaderMaterial = net_materials[i]
	m.set_shader_parameter("impact_pos", pos)
	_net_impact[i] = clampf(strength * 0.03, 0.0, 0.45)


func _process(delta: float) -> void:
	for i in net_materials.size():
		if _net_impact[i] > 0.001:
			_net_impact[i] = move_toward(_net_impact[i], 0.0, delta * 0.6)
			net_materials[i].set_shader_parameter("impact_amount", _net_impact[i])
