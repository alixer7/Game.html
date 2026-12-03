extends SceneTree
## Ball physics checks against real-world reference values (FIFA quality tests,
## measured strikes) and consistency of the predictor with the real ball.
## usage: godot --headless --path . -s res://tests/physics_test.gd

var problems: Array = []


func _initialize() -> void:
	seed(3)
	var b := Ball.make()
	root.add_child(b)
	_drop(b)
	_rolling(b)
	_lofted(b)
	_curl(b)
	_backspin(b)
	_shot(b)
	_woodwork(b)
	_predictor(b)
	_solver()
	if problems.is_empty():
		print("PHYSICS OK")
	else:
		for p in problems:
			print("  ! ", p)
	quit()


func _check(cond: bool, what: String) -> void:
	if not cond:
		problems.append(what)


func _run(b: Ball, t: float) -> void:
	var n := int(round(t * 60.0))
	for i in n:
		b.step(1.0 / 60.0)


## FIFA ball rebound test: dropped from 2 m onto natural grass it comes back up
## 0.6 - 0.85 m
func _drop(b: Ball) -> void:
	b.place(Vector3(0, 2.0 + Ball.RADIUS, 0))
	var peak := 0.0
	var went_down := false
	for i in 200:
		b.step(1.0 / 60.0)
		if b.vel.y > 0.0:
			went_down = true
		if went_down:
			peak = maxf(peak, b.position.y - Ball.RADIUS)
	print("drop 2 m: rebound %.2f m" % peak)
	_check(peak > 0.55 and peak < 0.95, "rebound height %.2f m (expected 0.6-0.85)" % peak)


func _roll_out(b: Ball, v0: float) -> Array:
	b.place(Vector3(-40, Ball.RADIUS, 0))
	b.kick(Vector3(v0, 0, 0), Vector3(0, 0, -v0 / Ball.RADIUS))
	var t := 0.0
	var t20 := -1.0
	var v20 := 0.0
	while t < 20.0 and b.vel.length() > 0.02:
		b.step(1.0 / 60.0)
		t += 1.0 / 60.0
		if t20 < 0.0 and b.position.x + 40.0 >= 20.0:
			t20 = t
			v20 = b.vel.length()
	return [b.position.x + 40.0, t, t20, v20]


func _rolling(b: Ball) -> void:
	var r5 := _roll_out(b, 5.0)
	var r10 := _roll_out(b, 10.0)
	var r15 := _roll_out(b, 15.0)
	print("rolling 5 m/s: stops after %.1f m (%.1f s)" % [r5[0], r5[1]])
	print("rolling 10 m/s: stops after %.1f m (%.1f s)" % [r10[0], r10[1]])
	print("rolling 15 m/s: stops after %.1f m (%.1f s), 20 m in %.2f s arriving at %.1f m/s" % [r15[0], r15[1], r15[2], r15[3]])
	_check(r5[0] > 7.0 and r5[0] < 16.0, "5 m/s roll distance %.1f" % r5[0])
	_check(r15[2] > 1.2 and r15[2] < 2.0, "15 m/s pass takes %.2f s for 20 m" % r15[2])


func _lofted(b: Ball) -> void:
	b.place(Vector3(-50, Ball.RADIUS, 0))
	var v := 25.0
	var a := deg_to_rad(32.0)
	b.kick(Vector3(v * cos(a), v * sin(a), 0), Vector3.ZERO)
	var t := 0.0
	var apex := 0.0
	var carry := 0.0
	while t < 6.0:
		var vy := b.vel.y
		b.step(1.0 / 60.0)
		t += 1.0 / 60.0
		apex = maxf(apex, b.position.y)
		if vy < 0.0 and b.vel.y >= 0.0:
			carry = b.position.x + 50.0
			break
	print("lofted 25 m/s @32 deg: carry %.1f m, apex %.1f m, hang %.2f s" % [carry, apex, t])
	# drag-free it would be 52 m; real long balls carry clearly less
	_check(carry > 33.0 and carry < 48.0, "long ball carry %.1f m" % carry)


func _curl(b: Ball) -> void:
	# free kick: 26 m/s, 9 rev/s of sidespin, 25 m to goal
	b.place(Vector3(-25, Ball.RADIUS, 0))
	var sp := 9.0 * TAU
	b.kick(Vector3(26.0 * cos(0.2), 26.0 * sin(0.2), 0), Vector3(0, sp, 0))
	var t := 0.0
	while b.position.x < 0.0 and t < 3.0:
		b.step(1.0 / 60.0)
		t += 1.0 / 60.0
	print("curled free kick: %.1f m sideways after 25 m (%.2f s), height %.1f m" % [-b.position.z, t, b.position.y])
	_check(-b.position.z > 1.5 and -b.position.z < 5.0, "free-kick curl %.1f m" % -b.position.z)


func _backspin(b: Ball) -> void:
	# chip: 15 m/s at 40 deg with backspin, then it checks up on landing
	b.place(Vector3(0, Ball.RADIUS, 0))
	var a := deg_to_rad(40.0)
	b.kick(Vector3(15 * cos(a), 15 * sin(a), 0), Vector3(0, 0, 30.0))
	var landed := -1.0
	var vx_before := 0.0
	var vx_after := 0.0
	for i in 300:
		var vy := b.vel.y
		var vx := b.vel.x
		b.step(1.0 / 60.0)
		if vy < 0.0 and b.vel.y > 0.0 and landed < 0.0:
			landed = b.position.x
			vx_before = vx
			vx_after = b.vel.x
	print("chip with backspin lands at %.1f m, pace %.1f -> %.1f m/s after the bounce" % [landed, vx_before, vx_after])
	_check(vx_after < vx_before * 0.8, "backspin does not check the ball up")


func _shot(b: Ball) -> void:
	b.place(Vector3(-20, Ball.RADIUS, 0))
	b.kick(Vector3(30, 2.0, 0), Vector3(0, 0, -15))
	var t := 0.0
	while b.position.x < 0.0 and t < 2.0:
		b.step(1.0 / 60.0)
		t += 1.0 / 60.0
	print("30 m/s shot covers 20 m in %.2f s (arrives at %.1f m/s)" % [t, b.vel.length()])
	_check(t > 0.62 and t < 0.85, "shot time %.2f" % t)


func _woodwork(b: Ball) -> void:
	var hits := [0]
	b.hit_woodwork.connect(func(_p, _s): hits[0] += 1)
	b.place(Vector3(40, 1.0, Pitch.GOAL_HALF_WIDTH))
	b.kick(Vector3(28, 0.4, 0), Vector3.ZERO)
	_run(b, 1.0)
	print("shot at the post: %d hit(s), ball now at %s moving %s" % [hits[0], str(b.position), str(b.vel)])
	_check(hits[0] >= 1 and b.position.x < Pitch.HALF_LENGTH, "ball went through the post")


func _predictor(b: Ball) -> void:
	b.place(Vector3(-30, Ball.RADIUS, 5))
	b.kick(Vector3(22, 9, -4), Vector3(4, 25, -10))
	var path := b.predict(3.0, 1.0 / 60.0)
	var worst := 0.0
	for i in 180:
		b.step(1.0 / 60.0)
		worst = maxf(worst, b.position.distance_to(path[i + 1]))
	print("predictor vs real ball over 3 s: max error %.4f m" % worst)
	_check(worst < 0.01, "prediction differs from the ball by %.3f m" % worst)


func _solver() -> void:
	# a ground pass solved to arrive at 6 m/s after 25 m really does
	var v0 := KickSolver.ground_speed_for(25.0, 6.0)
	var b := Ball.make()
	root.add_child(b)
	b.place(Vector3(0, Ball.RADIUS, 0))
	b.kick(Vector3(v0, 0, 0), Vector3(0, 0, -v0 / Ball.RADIUS))
	var t := 0.0
	while b.position.x < 25.0 and t < 10.0:
		b.step(1.0 / 60.0)
		t += 1.0 / 60.0
	print("solver: %.1f m/s to arrive at 6 m/s after 25 m -> %.2f m/s in %.2f s (table %.2f s)" % [v0, b.vel.length(), t, KickSolver.roll_time(v0, 25.0)])
	_check(absf(b.vel.length() - 6.0) < 0.35, "rolling tables disagree with the ball (%.2f m/s)" % b.vel.length())
	var vt := KickSolver.roll_speed_for_time(3.0, 0.6)
	b.place(Vector3(0, Ball.RADIUS, 0))
	b.kick(Vector3(vt, 0, 0), Vector3(0, 0, -vt / Ball.RADIUS))
	for i in 36:
		b.step(1.0 / 60.0)
	print("dribble touch: %.2f m/s covers %.2f m in 0.6 s (wanted 3.0)" % [vt, b.position.x])
	_check(absf(b.position.x - 3.0) < 0.06, "touch solver off by %.2f m" % (b.position.x - 3.0))
	b.queue_free()
