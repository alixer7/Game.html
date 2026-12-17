class_name WorldDef
extends RefCounted
## Hand-authored anchors of the world of Al-Qamar (metres, x east, z south, y up;
## north = -Z). Everything procedural is derived from these + fixed seeds, so the
## world is identical on every run and every device.

const HALF := 1024.0                     # world spans [-HALF, HALF] on x and z
const RES := 2.0                         # heightfield cell size (m)
const N := 1025                          # heightfield samples per side
const CHUNK := 64.0
const SEA := 0.0
const CITY_Y := 8.0
const CITADEL_Y := 15.0
const CANAL_Y := 6.2

# City walls (axis-aligned rectangle, corners rounded by towers)
const CITY_MIN := Vector2(-300, -280)
const CITY_MAX := Vector2(300, 240)

# Gates: position on the wall + yaw of the gate axis (direction of travel outwards)
const GATES := {
	"south": {"p": Vector2(0, 240), "out": Vector2(0, 1)},
	"west": {"p": Vector2(-300, 10), "out": Vector2(-1, 0)},
	"east": {"p": Vector2(300, -20), "out": Vector2(1, 0)},
	"north": {"p": Vector2(-70, -280), "out": Vector2(0, -1)},
}

# Districts (rectangles in plan: [min, max]); order matters for overlaps (first wins)
const DISTRICTS := [
	{"id": "citadel", "name": "The Citadel", "min": Vector2(-120, -280), "max": Vector2(110, -140)},
	{"id": "falls", "name": "Garden of the Falls", "min": Vector2(110, -280), "max": Vector2(215, -175)},
	{"id": "library", "name": "House of Knowledge", "min": Vector2(215, -280), "max": Vector2(300, -140)},
	{"id": "wealthy", "name": "Quarter of the Viziers", "min": Vector2(-300, -280), "max": Vector2(-120, -120)},
	{"id": "mosque", "name": "Great Mosque", "min": Vector2(-110, -110), "max": Vector2(-10, -10)},
	{"id": "bazaar", "name": "Grand Bazaar", "min": Vector2(-150, 20), "max": Vector2(60, 130)},
	{"id": "barracks", "name": "Guard Barracks", "min": Vector2(-300, 130), "max": Vector2(-175, 240)},
	{"id": "res_w", "name": "Western Quarter", "min": Vector2(-300, -120), "max": Vector2(-110, 130)},
	{"id": "res_c", "name": "Potters' Quarter", "min": Vector2(-175, 130), "max": Vector2(60, 240)},
	{"id": "res_e", "name": "Eastern Quarter", "min": Vector2(60, -175), "max": Vector2(300, 240)},
	{"id": "res_n", "name": "Scribes' Quarter", "min": Vector2(-10, -140), "max": Vector2(60, 20)},
]

# River from the northern mountains, over the Rock of the Falls, through the city
# as a canal and out to the harbour. [x, z, water level]
const RIVER := [
	[440, -1010, 96.0], [380, -860, 72.0], [300, -700, 50.0], [235, -540, 36.0], [195, -410, 28.0],
	[172, -318, 23.4], [165, -262, 22.6], [162, -232, 22.2],
	# waterfall drop
	[160, -214, 6.2], [148, -150, 6.2], [126, -86, 6.2], [138, -10, 6.2], [124, 70, 6.2], [92, 150, 6.2], [70, 240, 6.1],
	[52, 320, 4.2], [30, 390, 2.2], [12, 450, 0.6], [0, 520, -0.5],
]
const RIVER_WIDTH := 12.0
const FALLS_LIP := 7       # index of the last point above the waterfall

# Rock of the Falls (natural outcrop inside the north-east wall)
const FALLS_ROCK := {"c": Vector2(168, -262), "r": 46.0, "top": 23.0}

# Main roads [points], width; outside roads are dirt tracks
const ROADS := [
	{"id": "avenue_ns", "w": 12.0, "pts": [Vector2(0, 238), Vector2(0, 140), Vector2(-5, 20), Vector2(-5, -10), Vector2(0, -100), Vector2(0, -150)]},
	{"id": "avenue_ew", "w": 11.0, "pts": [Vector2(-298, 10), Vector2(-160, 12), Vector2(-5, 10), Vector2(110, 2), Vector2(200, -10), Vector2(298, -20)]},
	{"id": "citadel_in", "w": 9.0, "pts": [Vector2(0, -150), Vector2(0, -200)]},
	{"id": "north_st", "w": 8.0, "pts": [Vector2(-70, -278), Vector2(-70, -200), Vector2(-120, -130), Vector2(-120, -10), Vector2(-160, 12)]},
	{"id": "east_st", "w": 8.0, "pts": [Vector2(110, 2), Vector2(170, 90), Vector2(170, 236)]},
	{"id": "falls_walk", "w": 6.0, "pts": [Vector2(110, -140), Vector2(140, -190), Vector2(200, -200), Vector2(255, -170)]},
	# outside the walls
	{"id": "harbour_rd", "w": 9.0, "out": true, "pts": [Vector2(0, 242), Vector2(0, 300), Vector2(-10, 360), Vector2(0, 412)]},
	{"id": "desert_rd", "w": 6.0, "out": true, "pts": [Vector2(-302, 10), Vector2(-420, 30), Vector2(-560, 70), Vector2(-700, 110), Vector2(-820, 180), Vector2(-930, 210)]},
	{"id": "farm_rd", "w": 6.0, "out": true, "pts": [Vector2(302, -20), Vector2(420, -40), Vector2(540, -60), Vector2(650, -10), Vector2(760, 120), Vector2(840, 200)]},
	{"id": "mountain_rd", "w": 4.5, "out": true, "pts": [Vector2(-70, -282), Vector2(-90, -380), Vector2(-150, -480), Vector2(-220, -600), Vector2(-260, -720), Vector2(-320, -820), Vector2(-440, -900)]},
	{"id": "camp_rd", "w": 4.5, "out": true, "pts": [Vector2(650, -10), Vector2(760, -200), Vector2(860, -380)]},
]

# Points of interest outside the city
const SITES := {
	"oasis": Vector2(-700, 110),
	"desert_village": Vector2(-930, 210),
	"desert_ruins": Vector2(-640, -240),
	"farm_village_a": Vector2(560, -70),
	"farm_village_b": Vector2(780, 160),
	"orchards": Vector2(470, 120),
	"palm_grove": Vector2(-470, 260),
	"harbour": Vector2(0, 450),
	"lighthouse": Vector2(210, 540),
	"mountain_ruins": Vector2(-260, -720),
	"bandit_hideout": Vector2(-470, -920),
	"invader_camp": Vector2(860, -380),
	"watchtower_n": Vector2(-150, -480),
}

# Areas levelled at bake time for settlements and camps (radius in m)
const SITE_FLAT := {"oasis": 62.0, "desert_village": 56.0, "farm_village_a": 52.0, "farm_village_b": 52.0, "desert_ruins": 46.0,
	"mountain_ruins": 42.0, "bandit_hideout": 40.0, "invader_camp": 64.0, "watchtower_n": 16.0, "orchards": 40.0, "palm_grove": 30.0}
const OASIS_Y := 6.0
const OASIS_WATER := 5.3
const OASIS_POND_R := 17.0

static func district_at(p: Vector2) -> String:
	for d in DISTRICTS:
		var mn: Vector2 = d.min
		var mx: Vector2 = d.max
		if p.x >= mn.x and p.x < mx.x and p.y >= mn.y and p.y < mx.y:
			return d.id
	return "" if not in_city(p) else "res_e"

static func district_name(id: String) -> String:
	for d in DISTRICTS:
		if d.id == id:
			return d.name
	return ""

static func in_city(p: Vector2, margin := 0.0) -> bool:
	return p.x > CITY_MIN.x + margin and p.x < CITY_MAX.x - margin and p.y > CITY_MIN.y + margin and p.y < CITY_MAX.y - margin

static func chunk_of(p: Vector2) -> Vector2i:
	return Vector2i(floori(p.x / CHUNK), floori(p.y / CHUNK))

# --- polyline helpers ------------------------------------------------------------------
static func seg_dist(p: Vector2, a: Vector2, b: Vector2) -> Array:
	## [distance, t along segment]
	var ab := b - a
	var l2 := ab.length_squared()
	var t := 0.0 if l2 < 1e-6 else clampf((p - a).dot(ab) / l2, 0.0, 1.0)
	return [p.distance_to(a + ab * t), t]

static func river_pts() -> PackedVector2Array:
	var out := PackedVector2Array()
	for r in RIVER:
		out.append(Vector2(r[0], r[1]))
	return out

static func river_info(p: Vector2) -> Array:
	## [distance to river centreline, water level there, segment index]
	var best := INF
	var lvl := 0.0
	var si := 0
	for i in RIVER.size() - 1:
		var a := Vector2(RIVER[i][0], RIVER[i][1])
		var b := Vector2(RIVER[i + 1][0], RIVER[i + 1][1])
		var r := seg_dist(p, a, b)
		if r[0] < best:
			best = r[0]
			if i == FALLS_LIP:
				lvl = RIVER[i][2] if r[1] < 0.5 else RIVER[i + 1][2]
			else:
				lvl = lerpf(RIVER[i][2], RIVER[i + 1][2], r[1])
			si = i
	return [best, lvl, si]
