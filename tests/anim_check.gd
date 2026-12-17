extends SceneTree
## Numeric check of the baked gaits: stance-foot sliding and IK reach.
## godot --headless --path . -s res://tests/anim_check.gd

func _init() -> void:
	var B := preload("res://src/characters/anim/anim_bake.gd")
	var HA := preload("res://src/characters/anim/humanoid_anims.gd")
	var R := preload("res://src/characters/humanoid_rig.gd")
	var all := {}
	all.merge(HA.GAITS)
	all.merge(HA.COMBAT_GAITS)
	for gname in all:
		var gp: Dictionary = all[gname]
		var full := B.GAIT_DEFAULTS.duplicate()
		full.merge(gp, true)
		var n := 64
		var frames := B.gait_frames(gp, n)
		var D: float = float(full.v) * float(full.T)
		var d2: Vector2 = full.dir
		var dir := Vector3(d2.x, 0, d2.y).normalized()
		var max_slide := 0.0
		var max_reach_err := 0.0
		var min_sep := 9.0
		for side in [-1, 1]:
			var foot_i: int = R.FOOT_L if side < 0 else R.FOOT_R
			var prev := Vector3.INF
			for f in n:
				var ph := float(f) / n
				var u: float = fposmod(ph - (0.0 if side < 0 else float(full.phase_off)), 1.0)
				var gl := B.fk(frames[f])
				var toe_i := foot_i + 1
				var ball: Vector3 = (gl[toe_i] as Transform3D).origin
				var world := ball + dir * D * ph
				if u < float(full.duty) * 0.55 and u > 0.05:
					if prev != Vector3.INF:
						max_slide = maxf(max_slide, Vector2(world.x - prev.x, world.z - prev.z).length())
					prev = world
				else:
					prev = Vector3.INF
		for f in n:
			var gl2 := B.fk(frames[f])
			var a: Vector3 = (gl2[R.FOOT_L] as Transform3D).origin
			var b: Vector3 = (gl2[R.FOOT_R] as Transform3D).origin
			min_sep = minf(min_sep, Vector2(a.x - b.x, a.z - b.z).length())
		print("%-12s stride %.2f m  max stance slide/frame %.4f m  min foot sep %.3f m" % [gname, D, max_slide, min_sep])
	quit()
