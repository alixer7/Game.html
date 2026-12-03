class_name Team
extends RefCounted
## A team in a match: players, formation and the dynamic tactical shape.
##
## Team frame: fx in [-1, 1] from the team's own goal line to the opponent's, fy in
## [-1, 1] from the team's right touchline to its left one.

const FORMATIONS := {
	"4-3-3": [
		["GK", -0.96, 0.0], ["RB", -0.60, -0.66], ["CB", -0.70, -0.22], ["CB", -0.70, 0.22], ["LB", -0.60, 0.66],
		["CDM", -0.44, 0.0], ["CM", -0.26, -0.34], ["CM", -0.26, 0.34],
		["RW", -0.02, -0.68], ["ST", 0.04, 0.0], ["LW", -0.02, 0.68]],
	"4-4-2": [
		["GK", -0.96, 0.0], ["RB", -0.60, -0.66], ["CB", -0.70, -0.22], ["CB", -0.70, 0.22], ["LB", -0.60, 0.66],
		["RM", -0.24, -0.66], ["CM", -0.34, -0.2], ["CM", -0.34, 0.2], ["LM", -0.24, 0.66],
		["ST", 0.0, -0.16], ["ST", 0.0, 0.16]],
	"4-2-3-1": [
		["GK", -0.96, 0.0], ["RB", -0.60, -0.66], ["CB", -0.70, -0.22], ["CB", -0.70, 0.22], ["LB", -0.60, 0.66],
		["CDM", -0.44, -0.18], ["CDM", -0.44, 0.18], ["RW", -0.12, -0.62], ["CAM", -0.16, 0.0], ["LW", -0.12, 0.62],
		["ST", 0.04, 0.0]],
	"3-5-2": [
		["GK", -0.96, 0.0], ["CB", -0.68, -0.36], ["CB", -0.72, 0.0], ["CB", -0.68, 0.36],
		["RWB", -0.36, -0.78], ["CDM", -0.46, 0.0], ["CM", -0.28, -0.3], ["CM", -0.28, 0.3], ["LWB", -0.36, 0.78],
		["ST", 0.0, -0.16], ["ST", 0.0, 0.16]],
}

var index := 0
var name := ""
var short_name := ""
var color := Color.WHITE
var players: Array = []          # Array[Footballer]
var formation := "4-3-3"
var shape: Array = []            # [role, fx, fy] per slot
var attack_dir := 1              # +1 attacks towards +X
var opponent: Team
var score := 0
var human := false
var in_possession := false
var tactic_press := 0.5          # 0 = low block, 1 = high press
var tactic_width := 0.5
var line_height := 0.5
var data: Dictionary = {}


func setup_shape() -> void:
	shape = FORMATIONS.get(formation, FORMATIONS["4-3-3"])


func keeper() -> Footballer:
	for p in players:
		if p.keeper:
			return p
	return players[0]


func own_goal_x() -> float:
	return -Pitch.HALF_LENGTH * attack_dir


func opp_goal_x() -> float:
	return Pitch.HALF_LENGTH * attack_dir


func opp_goal() -> Vector3:
	return Vector3(opp_goal_x(), 0.0, 0.0)


func own_goal() -> Vector3:
	return Vector3(own_goal_x(), 0.0, 0.0)


## world -> team frame
func to_team(p: Vector3) -> Vector2:
	return Vector2(p.x * attack_dir / Pitch.HALF_LENGTH, -p.z * attack_dir / Pitch.HALF_WIDTH)


## team frame -> world
func to_world(f: Vector2) -> Vector3:
	return Vector3(f.x * Pitch.HALF_LENGTH * attack_dir, 0.0, -f.y * Pitch.HALF_WIDTH * attack_dir)


## distance-from-own-goal coordinate in metres (0 at own goal line, 105 at opponent's)
func depth_of(p: Vector3) -> float:
	return p.x * attack_dir + Pitch.HALF_LENGTH


## x (world) of the second-last opponent (offside line) for this team's attackers
func offside_line_x() -> float:
	var xs: Array = []
	for p in opponent.players:
		xs.append(p.position.x * attack_dir)
	xs.sort()
	var second_last: float = xs[xs.size() - 2] if xs.size() >= 2 else Pitch.HALF_LENGTH
	return maxf(second_last, 0.0) * attack_dir


## Dynamic formation target for a slot. ball_t is the ball in team frame.
func shape_target(slot: int, ball_t: Vector2, attacking: bool) -> Vector3:
	var s: Array = shape[slot]
	var role: String = s[0]
	var x0: float = s[1]
	var y0: float = s[2]
	if role == "GK":
		return to_world(Vector2(-0.96, 0.0))
	var x: float
	var y: float
	var defender := role in ["CB", "RB", "LB", "RWB", "LWB"]
	var forward := role in ["ST", "RW", "LW", "CF"]
	if attacking:
		# the whole block steps up with the ball: centre-backs reach the halfway
		# line when the ball is ~25 m from goal, midfield supports around the ball
		# (midfielders take up positions between the opponent's lines)
		x = x0 * 1.2 + ball_t.x * 0.62 + 0.514 + (line_height - 0.5) * 0.1
		y = y0 * (1.05 + 0.15 * tactic_width) + ball_t.y * 0.18
		if defender and role != "CB":
			# full-backs overlap on the ball side
			var same_side := signf(y0) == signf(ball_t.y) and absf(ball_t.y) > 0.2
			x += 0.16 if same_side else 0.05
		if role in ["RW", "LW", "RM", "LM"]:
			y = signf(y0) * maxf(absf(y), 0.8)
		if forward:
			# forwards play on the shoulder of the last defender
			var line_t := offside_line_x() * attack_dir / Pitch.HALF_LENGTH
			var depth := 0.025 if role in ["ST", "CF"] else 0.07
			x = maxf(x, minf(line_t - depth, ball_t.x + 0.7))
			x = maxf(x, ball_t.x + 0.05)
	else:
		# compact mid-block that drops with the ball
		x = x0 * 0.6 + ball_t.x * 0.48 - 0.03 + (tactic_press - 0.5) * 0.2
		y = y0 * 0.78 + ball_t.y * 0.34
		if forward:
			x = maxf(x, -0.22 + (tactic_press - 0.5) * 0.3)
	if defender:
		# back line: never deeper than the 6-yard box line, not much higher than the ball
		x = clampf(x, -0.88, maxf(ball_t.x - (0.04 if not attacking else -0.1), -0.88))
		x = minf(x, 0.35 + line_height * 0.2)
	x = clampf(x, -0.9, 0.9)
	y = clampf(y, -0.93, 0.93)
	return to_world(Vector2(x, y))


## defensive line (world x) used to keep the back four aligned
func back_line_x(ball_t: Vector2) -> float:
	var x := ball_t.x * 0.48 - 0.45 + (line_height - 0.5) * 0.2
	x = clampf(x, -0.86, 0.3)
	return x * Pitch.HALF_LENGTH * attack_dir
