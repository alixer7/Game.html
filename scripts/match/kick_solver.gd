class_name KickSolver
extends RefCounted
## Computes kick velocities that land the ball where intended, using the same physics
## model as Ball (rolling resistance, drag crisis, gravity, Magnus curl).


# Rolling ball: distance and time to come to rest as functions of the speed,
# tabulated once from the same deceleration model as Ball (rolling resistance +
# drag with the drag crisis) and inverted by binary search. Every query is then
# O(log n) instead of a step-by-step integration (the AI makes many per decision).
const TABLE_DV := 0.05
const TABLE_VMAX := 50.0
static var _S := PackedFloat32Array()   # distance to rest from speed i * TABLE_DV
static var _T := PackedFloat32Array()   # time to rest from speed i * TABLE_DV


static func roll_decel(v: float) -> float:
	return Ball.roll_decel(v)


static func _ensure_table() -> void:
	if _S.size() > 0:
		return
	var n := int(TABLE_VMAX / TABLE_DV) + 1
	_S.resize(n)
	_T.resize(n)
	var s := 0.0
	var t := 0.0
	for i in range(1, n):
		var vm := (float(i) - 0.5) * TABLE_DV
		var a := roll_decel(vm)
		s += vm / a * TABLE_DV
		t += TABLE_DV / a
		_S[i] = s
		_T[i] = t


static func _interp(tab: PackedFloat32Array, v: float) -> float:
	var x := clampf(v / TABLE_DV, 0.0, float(tab.size() - 1))
	var i := mini(int(x), tab.size() - 2)
	return lerpf(tab[i], tab[i + 1], x - float(i))


## speed whose distance-to-rest is s
static func _v_for_dist(s: float) -> float:
	var lo := 0
	var hi := _S.size() - 1
	if s >= _S[hi]:
		return TABLE_VMAX
	while hi - lo > 1:
		var mid := (lo + hi) >> 1
		if _S[mid] < s:
			lo = mid
		else:
			hi = mid
	var f := (s - _S[lo]) / maxf(_S[hi] - _S[lo], 1e-6)
	return (float(lo) + f) * TABLE_DV


## speed of a rolling ball after travelling `dist` metres from initial speed v0
## (returns -1 if it stops before)
static func roll_speed_after(v0: float, dist: float) -> float:
	_ensure_table()
	var s0 := _interp(_S, v0)
	if dist >= s0:
		return -1.0
	return _v_for_dist(s0 - dist)


## time for a rolling ball to cover `dist` (INF if it stops before)
static func roll_time(v0: float, dist: float) -> float:
	_ensure_table()
	var s0 := _interp(_S, v0)
	if dist >= s0:
		return INF
	var v1 := _v_for_dist(s0 - dist)
	return _interp(_T, v0) - _interp(_T, v1)


## initial speed for a ground pass that still has `arrive` m/s after `dist` metres
static func ground_speed_for(dist: float, arrive: float) -> float:
	_ensure_table()
	return minf(_v_for_dist(_interp(_S, arrive) + dist), 45.0)


## speed whose time-to-rest is t
static func _v_for_time(t: float) -> float:
	var lo := 0
	var hi := _T.size() - 1
	if t >= _T[hi]:
		return TABLE_VMAX
	while hi - lo > 1:
		var mid := (lo + hi) >> 1
		if _T[mid] < t:
			lo = mid
		else:
			hi = mid
	var f := (t - _T[lo]) / maxf(_T[hi] - _T[lo], 1e-6)
	return (float(lo) + f) * TABLE_DV


## distance a rolling ball covers in `t` seconds from speed v0 (it may stop before)
static func roll_dist_in(v0: float, t: float) -> float:
	_ensure_table()
	var t0 := _interp(_T, v0)
	var s0 := _interp(_S, v0)
	if t0 <= t:
		return s0
	return s0 - _interp(_S, _v_for_time(t0 - t))


## speed after rolling for `t` seconds from v0
static func roll_speed_in(v0: float, t: float) -> float:
	_ensure_table()
	var t0 := _interp(_T, v0)
	if t0 <= t:
		return 0.0
	return _v_for_time(t0 - t)


## initial speed so that a rolling ball covers `dist` metres in `t` seconds (used for
## dribble touches and first touches: the ball has to be where the foot will be)
static func roll_speed_for_time(dist: float, t: float) -> float:
	_ensure_table()
	if dist <= 0.0:
		return 0.0
	var lo := 0.0
	var hi := 40.0
	for i in 22:
		var mid := (lo + hi) * 0.5
		if roll_dist_in(mid, t) < dist:
			lo = mid
		else:
			hi = mid
	return (lo + hi) * 0.5


## Ground pass velocity (with rolling spin) from p0 towards target.
static func ground_pass(p0: Vector3, target: Vector3, arrive := 6.0) -> Array:
	var d := Vector3(target.x - p0.x, 0.0, target.z - p0.z)
	var dist := d.length()
	var dir := d / maxf(dist, 1e-3)
	var v0 := ground_speed_for(dist, arrive)
	var vel := dir * v0
	# a touch of loft for long ground passes looks natural (ball skims for a moment)
	vel.y = clampf((v0 - 14.0) * 0.08, 0.0, 1.2)
	var spin := Vector3(vel.z, 0.0, -vel.x) / Ball.RADIUS
	return [vel, spin]


## Where (and when) the trajectory first crosses the vertical plane through `target`
## perpendicular to the horizontal direction p0 -> target. Returns [point, time] or [].
static func _crossing(p0: Vector3, v0: Vector3, spin: Vector3, target: Vector3, max_t := 6.0) -> Array:
	var sim := Ball.Sim.new()
	sim.p = p0
	sim.v = v0
	sim.s = spin
	sim.frame = false
	var n := Vector3(target.x - p0.x, 0.0, target.z - p0.z)
	var dist := n.length()
	n /= maxf(dist, 1e-3)
	var dt := 0.015
	var t := 0.0
	var prev := p0
	while t < max_t:
		sim.advance(dt)
		t += dt
		var proj := (sim.p - p0).dot(n)
		if proj >= dist:
			var prev_proj := (prev - p0).dot(n)
			var u := (dist - prev_proj) / maxf(proj - prev_proj, 1e-5)
			return [prev.lerp(sim.p, u), t - dt + dt * u]
		if sim.v.length() < 0.3 and sim.p.y <= Ball.RADIUS + 0.01:
			return []
		prev = sim.p
	return []


## Initial velocity of magnitude `speed` whose path passes through `target` (shots,
## lobs, crosses). `spin` adds curl / backspin. Shooting-method iteration.
static func aim_through(p0: Vector3, target: Vector3, speed: float, spin := Vector3.ZERO, loft_bias := 0.0) -> Vector3:
	var aim_pt := target + Vector3(0.0, loft_bias, 0.0)
	var best := (target - p0).normalized() * speed
	var best_err := INF
	for i in 10:
		var dir := (aim_pt - p0).normalized()
		var v := dir * speed
		var res := _crossing(p0, v, spin, target)
		if res.is_empty():
			# too weak / lands short: aim higher
			aim_pt.y += maxf(1.0, p0.distance_to(target) * 0.15)
			continue
		var hit: Vector3 = res[0]
		var err := target - hit
		var e := err.length()
		if e < best_err:
			best_err = e
			best = v
		if e < 0.04:
			break
		aim_pt += err
	return best


## Lofted ball that comes down at `target` (first landing near target, height ~ h_target)
## launched at elevation `elev` (radians). Returns velocity.
static func lob_to(p0: Vector3, target: Vector3, elev: float, spin := Vector3.ZERO, h_target := Ball.RADIUS) -> Vector3:
	var d := Vector3(target.x - p0.x, 0.0, target.z - p0.z)
	var dist := d.length()
	var dir := d / maxf(dist, 1e-3)
	var mk := func(spd: float) -> Vector3:
		return dir * (spd * cos(elev)) + Vector3.UP * (spd * sin(elev))
	# drag-free estimate (plus a little for drag), then secant iterations on the
	# landing distance: ~5 flight simulations instead of a long bisection
	var x0 := clampf(sqrt(maxf(dist, 0.5) * Ball.GRAVITY / maxf(sin(2.0 * absf(elev)), 0.25)) * 1.1, 2.0, 45.0)
	var f0 := _descend_reach(p0, mk.call(x0), spin, h_target, dir) - dist
	if absf(f0) < 0.12:
		return mk.call(x0)
	var x1 := clampf(x0 * (0.9 if f0 > 0.0 else 1.12), 2.0, 45.0)
	var f1 := _descend_reach(p0, mk.call(x1), spin, h_target, dir) - dist
	for i in 7:
		if absf(f1) < 0.12 or absf(f1 - f0) < 1e-4:
			break
		var x2 := clampf(x1 - f1 * (x1 - x0) / (f1 - f0), 2.0, 45.0)
		x0 = x1
		f0 = f1
		x1 = x2
		f1 = _descend_reach(p0, mk.call(x1), spin, h_target, dir) - dist
	return mk.call(x1)


## horizontal distance along dir at which the ball comes down through height h
static func _descend_reach(p0: Vector3, v0: Vector3, spin: Vector3, h: float, dir: Vector3) -> float:
	var land := _landing(p0, v0, spin, h)
	return (land[0] - p0).dot(dir)


## first point (and time) where the ball comes down through height h. A bounce
## inside a step counts as landing too (for h at ground level the ball never
## shows a downward velocity below h, it is already bouncing back up).
static func _landing(p0: Vector3, v0: Vector3, spin: Vector3, h: float) -> Array:
	var sim := Ball.Sim.new()
	sim.p = p0
	sim.v = v0
	sim.s = spin
	sim.frame = false
	var dt := 0.02
	var t := 0.0
	var prev := p0
	var prev_v := v0
	while t < 8.0:
		sim.advance(dt)
		t += dt
		var bounced := prev_v.y < 0.0 and sim.v.y >= 0.0
		var crossed := sim.v.y < 0.0 and sim.p.y <= h
		if (bounced or crossed) and prev.y >= h and prev_v.y < 0.0:
			var th := minf((prev.y - h) / maxf(-prev_v.y, 1e-3), dt)
			return [prev + Vector3(prev_v.x, 0.0, prev_v.z) * th + Vector3(0.0, h - prev.y, 0.0), t - dt + th]
		prev = sim.p
		prev_v = sim.v
	return [sim.p, t]


## flight time of a lofted ball until it comes down to height h
static func flight_time(p0: Vector3, v0: Vector3, spin: Vector3, h := Ball.RADIUS) -> float:
	return _landing(p0, v0, spin, h)[1]


## Predicts where a moving receiver should get a ground pass: iterates on the ball's
## travel time. Returns [target_point, travel_time].
static func lead_target(p0: Vector3, recv_pos: Vector3, recv_vel: Vector3, arrive: float, lead_scale := 1.0) -> Array:
	var target := recv_pos
	var t := 0.0
	for i in 4:
		var dist := Vector3(target.x - p0.x, 0.0, target.z - p0.z).length()
		var v0 := ground_speed_for(dist, arrive)
		t = roll_time(v0, dist)
		if t == INF:
			t = dist / maxf(arrive, 1.0)
		target = recv_pos + recv_vel * t * lead_scale
		target = Pitch.clamp_to_pitch(target, -0.5)
	return [target, t]
