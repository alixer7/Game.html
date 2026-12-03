class_name Pitch
extends RefCounted
## Pitch dimensions and geometry helpers (metres).
## World frame: X along the length (goals at x = +-HALF_LENGTH), Z across the width
## (touchlines at z = +-HALF_WIDTH), Y up. The pitch centre is the origin.

const LENGTH := 105.0
const WIDTH := 68.0
const HALF_LENGTH := LENGTH * 0.5
const HALF_WIDTH := WIDTH * 0.5
const GOAL_HALF_WIDTH := 3.66
const GOAL_HEIGHT := 2.44
const GOAL_DEPTH := 2.2
const POST_RADIUS := 0.06
const PENALTY_AREA_DEPTH := 16.5
const PENALTY_AREA_HALF_WIDTH := 20.16
const GOAL_AREA_DEPTH := 5.5
const GOAL_AREA_HALF_WIDTH := 9.16
const PENALTY_SPOT := 11.0
const CENTER_CIRCLE_RADIUS := 9.15
const CORNER_ARC_RADIUS := 1.0
const LINE_WIDTH := 0.12
const BALL_RADIUS := 0.11
# area around the pitch that is still grass (run-off), boards beyond it
const RUNOFF_SIDE := 6.0
const RUNOFF_END := 7.0


## x coordinate of the goal line a team defends. side = -1 (left goal) or +1 (right goal)
static func goal_x(side: int) -> float:
	return HALF_LENGTH * side


static func goal_center(side: int) -> Vector3:
	return Vector3(HALF_LENGTH * side, 0.0, 0.0)


static func in_pitch(p: Vector3, margin := 0.0) -> bool:
	return absf(p.x) <= HALF_LENGTH + margin and absf(p.z) <= HALF_WIDTH + margin


static func in_penalty_area(p: Vector3, side: int, margin := 0.0) -> bool:
	var gx := HALF_LENGTH * side
	return absf(p.z) <= PENALTY_AREA_HALF_WIDTH + margin and (p.x - gx) * -side <= PENALTY_AREA_DEPTH + margin and (p.x - gx) * -side >= -margin


static func in_goal_area(p: Vector3, side: int) -> bool:
	var gx := HALF_LENGTH * side
	return absf(p.z) <= GOAL_AREA_HALF_WIDTH and (p.x - gx) * -side <= GOAL_AREA_DEPTH and (p.x - gx) * -side >= 0.0


static func penalty_spot(side: int) -> Vector3:
	return Vector3((HALF_LENGTH - PENALTY_SPOT) * side, 0.0, 0.0)


static func clamp_to_pitch(p: Vector3, margin := 0.0) -> Vector3:
	return Vector3(clampf(p.x, -HALF_LENGTH - margin, HALF_LENGTH + margin), p.y, clampf(p.z, -HALF_WIDTH - margin, HALF_WIDTH + margin))
