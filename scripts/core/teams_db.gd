class_name TeamsDB
extends RefCounted
## Fictional clubs, kits and generated squads (names, numbers, attributes, looks).

const TEAMS := [
	{"id": "falcons", "en": "Desert Falcons", "ar": "صقور الصحراء", "short": "DSF", "ovr": 84, "form": "4-3-3",
		"home": {"shirt_a": "d9a520", "shirt_b": "1a1a1a", "sleeve_col": "d9a520", "shorts_a": "141414", "shorts_b": "d9a520", "socks_a": "141414", "socks_b": "d9a520", "trim_col": "141414", "number_fill": "141414", "number_outline": "fff2c0", "boots_col": "f0f0f0", "stripes": 0, "sock_hoops": 1},
		"away": {"shirt_a": "f4f4f4", "shirt_b": "d9a520", "sleeve_col": "f4f4f4", "shorts_a": "f4f4f4", "shorts_b": "d9a520", "socks_a": "f4f4f4", "socks_b": "d9a520", "trim_col": "d9a520", "number_fill": "1a1a1a", "number_outline": "d9a520", "boots_col": "1a1a1a", "stripes": 0}},
	{"id": "royal", "en": "Royal Blues", "ar": "الملكي الأزرق", "short": "RYB", "ovr": 85, "form": "4-2-3-1",
		"home": {"shirt_a": "1a3fa8", "shirt_b": "0c1f5c", "sleeve_col": "1a3fa8", "shorts_a": "f2f2f2", "shorts_b": "1a3fa8", "socks_a": "1a3fa8", "socks_b": "f2f2f2", "trim_col": "f2f2f2", "number_fill": "f2f2f2", "number_outline": "0c1f5c", "boots_col": "f2f2f2", "stripes": 0},
		"away": {"shirt_a": "f2f2f2", "shirt_b": "1a3fa8", "sleeve_col": "1a3fa8", "shorts_a": "1a3fa8", "shorts_b": "f2f2f2", "socks_a": "f2f2f2", "socks_b": "1a3fa8", "trim_col": "1a3fa8", "number_fill": "1a3fa8", "number_outline": "f2f2f2", "boots_col": "1a3fa8", "stripes": 0}},
	{"id": "lions", "en": "Red Lions", "ar": "الأسود الحمر", "short": "RDL", "ovr": 83, "form": "4-3-3",
		"home": {"shirt_a": "c8102e", "shirt_b": "7a0019", "sleeve_col": "c8102e", "shorts_a": "f5f5f5", "shorts_b": "c8102e", "socks_a": "c8102e", "socks_b": "f5f5f5", "trim_col": "f5f5f5", "number_fill": "f5f5f5", "number_outline": "5a0010", "boots_col": "111111", "stripes": 0},
		"away": {"shirt_a": "111111", "shirt_b": "c8102e", "sleeve_col": "111111", "shorts_a": "111111", "shorts_b": "c8102e", "socks_a": "111111", "socks_b": "c8102e", "trim_col": "c8102e", "number_fill": "f5f5f5", "number_outline": "c8102e", "boots_col": "c8102e", "stripes": 0}},
	{"id": "nour", "en": "Al-Nour", "ar": "النور", "short": "NOR", "ovr": 80, "form": "4-4-2",
		"home": {"shirt_a": "0f7a3e", "shirt_b": "f2f2f2", "sleeve_col": "0f7a3e", "shorts_a": "f2f2f2", "shorts_b": "0f7a3e", "socks_a": "0f7a3e", "socks_b": "f2f2f2", "trim_col": "f2f2f2", "number_fill": "f2f2f2", "number_outline": "084020", "boots_col": "f2f2f2", "stripes": 0, "sock_hoops": 1},
		"away": {"shirt_a": "f2f2f2", "shirt_b": "0f7a3e", "sleeve_col": "f2f2f2", "shorts_a": "0f7a3e", "shorts_b": "f2f2f2", "socks_a": "f2f2f2", "socks_b": "0f7a3e", "trim_col": "0f7a3e", "number_fill": "0f7a3e", "number_outline": "f2f2f2", "boots_col": "0f7a3e", "stripes": 0}},
	{"id": "atlas", "en": "Atlas United", "ar": "أطلس يونايتد", "short": "ATL", "ovr": 79, "form": "4-3-3",
		"home": {"shirt_a": "f0f0f0", "shirt_b": "b3121b", "sleeve_col": "b3121b", "shorts_a": "b3121b", "shorts_b": "f0f0f0", "socks_a": "b3121b", "socks_b": "0a6b3a", "trim_col": "0a6b3a", "number_fill": "b3121b", "number_outline": "f0f0f0", "boots_col": "0a6b3a", "stripes": 1, "sock_hoops": 1},
		"away": {"shirt_a": "0a6b3a", "shirt_b": "08502b", "sleeve_col": "0a6b3a", "shorts_a": "0a6b3a", "shorts_b": "f0f0f0", "socks_a": "0a6b3a", "socks_b": "f0f0f0", "trim_col": "b3121b", "number_fill": "f0f0f0", "number_outline": "b3121b", "boots_col": "f0f0f0", "stripes": 0}},
	{"id": "nile", "en": "Nile Stars", "ar": "نجوم النيل", "short": "NIL", "ovr": 78, "form": "4-2-3-1",
		"home": {"shirt_a": "6cb4e4", "shirt_b": "13294b", "sleeve_col": "6cb4e4", "shorts_a": "13294b", "shorts_b": "6cb4e4", "socks_a": "6cb4e4", "socks_b": "13294b", "trim_col": "13294b", "number_fill": "13294b", "number_outline": "ffffff", "boots_col": "ffffff", "stripes": 0},
		"away": {"shirt_a": "13294b", "shirt_b": "6cb4e4", "sleeve_col": "13294b", "shorts_a": "13294b", "shorts_b": "6cb4e4", "socks_a": "13294b", "socks_b": "6cb4e4", "trim_col": "6cb4e4", "number_fill": "6cb4e4", "number_outline": "0a1426", "boots_col": "6cb4e4", "stripes": 0}},
	{"id": "waves", "en": "Gulf Waves", "ar": "أمواج الخليج", "short": "GLF", "ovr": 77, "form": "3-5-2",
		"home": {"shirt_a": "14224a", "shirt_b": "f26a1b", "sleeve_col": "14224a", "shorts_a": "14224a", "shorts_b": "f26a1b", "socks_a": "f26a1b", "socks_b": "14224a", "trim_col": "f26a1b", "number_fill": "f26a1b", "number_outline": "ffffff", "boots_col": "f26a1b", "stripes": 0},
		"away": {"shirt_a": "f26a1b", "shirt_b": "14224a", "sleeve_col": "f26a1b", "shorts_a": "f2f2f2", "shorts_b": "14224a", "socks_a": "f26a1b", "socks_b": "14224a", "trim_col": "14224a", "number_fill": "14224a", "number_outline": "ffffff", "boots_col": "14224a", "stripes": 0}},
	{"id": "phoenix", "en": "Phoenix City", "ar": "مدينة العنقاء", "short": "PHX", "ovr": 76, "form": "4-4-2",
		"home": {"shirt_a": "f07b15", "shirt_b": "111111", "sleeve_col": "111111", "shorts_a": "111111", "shorts_b": "f07b15", "socks_a": "f07b15", "socks_b": "111111", "trim_col": "111111", "number_fill": "111111", "number_outline": "fbd2a8", "boots_col": "111111", "stripes": 0},
		"away": {"shirt_a": "f6f6f6", "shirt_b": "f07b15", "sleeve_col": "f07b15", "shorts_a": "f6f6f6", "shorts_b": "f07b15", "socks_a": "f6f6f6", "socks_b": "f07b15", "trim_col": "f07b15", "number_fill": "f07b15", "number_outline": "111111", "boots_col": "f07b15", "stripes": 0}},
	{"id": "wolves", "en": "Northern Wolves", "ar": "ذئاب الشمال", "short": "NWO", "ovr": 75, "form": "4-3-3",
		"home": {"shirt_a": "6b6f76", "shirt_b": "2b2e33", "sleeve_col": "6b6f76", "shorts_a": "2b2e33", "shorts_b": "f2d21b", "socks_a": "2b2e33", "socks_b": "f2d21b", "trim_col": "f2d21b", "number_fill": "f2d21b", "number_outline": "2b2e33", "boots_col": "f2d21b", "stripes": 0, "sock_hoops": 1},
		"away": {"shirt_a": "f2d21b", "shirt_b": "2b2e33", "sleeve_col": "f2d21b", "shorts_a": "2b2e33", "shorts_b": "f2d21b", "socks_a": "f2d21b", "socks_b": "2b2e33", "trim_col": "2b2e33", "number_fill": "2b2e33", "number_outline": "f2d21b", "boots_col": "2b2e33", "stripes": 0}},
	{"id": "coastal", "en": "Coastal Athletic", "ar": "الساحل الرياضي", "short": "CST", "ovr": 74, "form": "4-4-2",
		"home": {"shirt_a": "f4f4f4", "shirt_b": "11857a", "sleeve_col": "11857a", "shorts_a": "11857a", "shorts_b": "f4f4f4", "socks_a": "f4f4f4", "socks_b": "11857a", "trim_col": "11857a", "number_fill": "11857a", "number_outline": "e8fffb", "boots_col": "11857a", "stripes": 0, "sock_hoops": 1},
		"away": {"shirt_a": "11857a", "shirt_b": "0a524b", "sleeve_col": "11857a", "shorts_a": "f4f4f4", "shorts_b": "11857a", "socks_a": "11857a", "socks_b": "f4f4f4", "trim_col": "f4f4f4", "number_fill": "f4f4f4", "number_outline": "0a524b", "boots_col": "f4f4f4", "stripes": 0}},
	{"id": "eagles", "en": "Olympic Eagles", "ar": "النسور الأولمبية", "short": "OLE", "ovr": 81, "form": "4-2-3-1",
		"home": {"shirt_a": "5b2a86", "shirt_b": "f2f2f2", "sleeve_col": "5b2a86", "shorts_a": "f2f2f2", "shorts_b": "5b2a86", "socks_a": "5b2a86", "socks_b": "f2f2f2", "trim_col": "f2f2f2", "number_fill": "f2f2f2", "number_outline": "2f1347", "boots_col": "f2f2f2", "stripes": 0},
		"away": {"shirt_a": "f2f2f2", "shirt_b": "5b2a86", "sleeve_col": "f2f2f2", "shorts_a": "5b2a86", "shorts_b": "f2f2f2", "socks_a": "f2f2f2", "socks_b": "5b2a86", "trim_col": "5b2a86", "number_fill": "5b2a86", "number_outline": "e6d9f2", "boots_col": "5b2a86", "stripes": 0}},
	{"id": "victoria", "en": "Victoria Sporting", "ar": "فيكتوريا سبورتنغ", "short": "VIC", "ovr": 82, "form": "4-3-3",
		"home": {"shirt_a": "f2f2f2", "shirt_b": "111111", "sleeve_col": "111111", "shorts_a": "111111", "shorts_b": "f2f2f2", "socks_a": "f2f2f2", "socks_b": "111111", "trim_col": "d4af37", "number_fill": "f2f2f2", "number_outline": "111111", "boots_col": "d4af37", "stripes": 1, "sock_hoops": 1},
		"away": {"shirt_a": "d4af37", "shirt_b": "111111", "sleeve_col": "d4af37", "shorts_a": "111111", "shorts_b": "d4af37", "socks_a": "111111", "socks_b": "d4af37", "trim_col": "111111", "number_fill": "111111", "number_outline": "f2f2f2", "boots_col": "111111", "stripes": 0}},
]

const FIRST := [["Omar", "عمر"], ["Youssef", "يوسف"], ["Karim", "كريم"], ["Ahmed", "أحمد"], ["Khalid", "خالد"],
	["Tariq", "طارق"], ["Sami", "سامي"], ["Rami", "رامي"], ["Fares", "فارس"], ["Hassan", "حسن"], ["Bilal", "بلال"],
	["Nabil", "نبيل"], ["Ziad", "زياد"], ["Majid", "ماجد"], ["Adel", "عادل"], ["Walid", "وليد"], ["Hamza", "حمزة"],
	["Amir", "أمير"], ["Faisal", "فيصل"], ["Mazen", "مازن"], ["Lucas", "لوكاس"], ["Diego", "دييغو"], ["Marco", "ماركو"],
	["Jonas", "يوناس"], ["Kofi", "كوفي"], ["Ivan", "إيفان"], ["Sergio", "سيرجيو"], ["Mateo", "ماتيو"], ["Leon", "ليون"],
	["Andre", "أندريه"], ["Hugo", "هوغو"], ["Emre", "أمره"], ["Malik", "مالك"], ["Idris", "إدريس"], ["Nadir", "نادر"]]
const LAST := [["Haddad", "حداد"], ["Mansour", "منصور"], ["Khalil", "خليل"], ["Nasser", "ناصر"], ["Saleh", "صالح"],
	["Farouk", "فاروق"], ["Rahman", "رحمن"], ["Aziz", "عزيز"], ["Qasim", "قاسم"], ["Jaber", "جابر"], ["Darwish", "درويش"],
	["Hamdan", "حمدان"], ["Sabri", "صبري"], ["Najjar", "نجار"], ["Bakr", "بكر"], ["Zaki", "زكي"], ["Tamimi", "تميمي"],
	["Shami", "شامي"], ["Masri", "مصري"], ["Moreau", "مورو"], ["Alvarez", "ألفاريز"], ["Bellini", "بيليني"],
	["Weber", "فيبر"], ["Mensah", "منساه"], ["Petrov", "بيتروف"], ["Lopes", "لوبيز"], ["Santos", "سانتوس"],
	["Kovac", "كوفاتش"], ["Diallo", "ديالو"], ["Yilmaz", "يلماز"], ["Okafor", "أوكافور"], ["Ferreira", "فيريرا"],
	["Benali", "بن علي"], ["Toure", "توريه"], ["Haidar", "حيدر"], ["Suleiman", "سليمان"], ["Youness", "يونس"],
	["Karam", "كرم"], ["Ashour", "عاشور"], ["Rashed", "راشد"], ["Hilal", "هلال"], ["Ibrahim", "إبراهيم"],
	["Mostafa", "مصطفى"], ["Othman", "عثمان"], ["Ghanem", "غانم"], ["Silva", "سيلفا"], ["Costa", "كوستا"],
	["Novak", "نوفاك"], ["Keller", "كيلر"], ["Rossi", "روسي"], ["Duarte", "دوارتي"], ["Mbeki", "مبيكي"],
	["Osei", "أوسي"], ["Laurent", "لوران"], ["Hansen", "هانسن"], ["Ortega", "أورتيغا"], ["Sahin", "شاهين"],
	["Fadel", "فاضل"], ["Wahbi", "وهبي"], ["Bouzid", "بوزيد"], ["Amrani", "العمراني"]]

const SKIN_TINTS := [Color(1.0, 1.0, 1.0), Color(0.95, 0.86, 0.76), Color(0.85, 0.72, 0.6), Color(0.7, 0.56, 0.44)]

# role -> attribute bias (pace, dribbling, passing, shooting, power, defending, physical, keeping)
const ROLE_BIAS := {
	"GK": [-18, -25, -12, -35, 0, -20, 2, 10],
	"CB": [-6, -14, -6, -24, 2, 8, 8, -60],
	"RB": [4, -4, -2, -20, -4, 2, 0, -60], "LB": [4, -4, -2, -20, -4, 2, 0, -60],
	"RWB": [6, 0, 0, -16, -4, -2, 0, -60], "LWB": [6, 0, 0, -16, -4, -2, 0, -60],
	"CDM": [-4, -4, 3, -12, 2, 4, 6, -60], "CM": [-1, 1, 5, -6, 0, -4, 0, -60],
	"CAM": [1, 6, 6, 0, -2, -18, -6, -60], "RM": [5, 4, 1, -6, -4, -12, -4, -60], "LM": [5, 4, 1, -6, -4, -12, -4, -60],
	"RW": [8, 7, 0, 0, -4, -24, -6, -60], "LW": [8, 7, 0, 0, -4, -24, -6, -60],
	"ST": [4, 2, -6, 8, 6, -28, 4, -60],
}
const FORMATION_NUMBERS := [1, 2, 4, 5, 3, 6, 8, 10, 7, 9, 11]


static func count() -> int:
	return TEAMS.size()


static func info(i: int) -> Dictionary:
	return TEAMS[clampi(i, 0, TEAMS.size() - 1)]


static func parse_kit(k: Dictionary) -> Dictionary:
	var out := {}
	for key in k:
		var v = k[key]
		if v is String:
			out[key] = Color.html(v)
		else:
			out[key] = float(v)
	return out


static func kit_color(t: Dictionary, which := "home") -> Color:
	return Color.html(t[which]["shirt_a"])


## builds the full squad data (deterministic per team)
static func build_squad(i: int) -> Dictionary:
	var t: Dictionary = info(i)
	var rng := RandomNumberGenerator.new()
	rng.seed = hash(t["id"])
	var form: String = t["form"]
	var shape: Array = Team.FORMATIONS[form]
	var players: Array = []
	var used := {}
	for slot in shape.size():
		var role: String = shape[slot][0]
		var fi := rng.randi_range(0, FIRST.size() - 1)
		var li := rng.randi_range(0, LAST.size() - 1)
		while used.has(li):
			li = (li + 1) % LAST.size()
		used[li] = true
		var base: int = t["ovr"] + rng.randi_range(-5, 4)
		var bias: Array = ROLE_BIAS.get(role, ROLE_BIAS["CM"])
		var stats := {
			"pace": clampi(base + bias[0] + rng.randi_range(-6, 6), 35, 97),
			"dribbling": clampi(base + bias[1] + rng.randi_range(-6, 6), 30, 96),
			"passing": clampi(base + bias[2] + rng.randi_range(-6, 6), 30, 96),
			"shooting": clampi(base + bias[3] + rng.randi_range(-6, 6), 20, 96),
			"power": clampi(base + bias[4] + rng.randi_range(-6, 6), 40, 96),
			"defending": clampi(base + bias[5] + rng.randi_range(-6, 6), 20, 95),
			"physical": clampi(base + bias[6] + rng.randi_range(-6, 6), 40, 95),
			"keeping": clampi(base + bias[7] + rng.randi_range(-4, 4), 10, 94),
		}
		stats["accel"] = clampi(stats["pace"] + rng.randi_range(-6, 6), 35, 97)
		stats["agility"] = clampi((stats["dribbling"] + stats["pace"]) / 2 + rng.randi_range(-6, 6), 35, 97)
		var head := "B" if rng.randf() < 0.35 else "A"
		var tint: Color = SKIN_TINTS[rng.randi_range(0, SKIN_TINTS.size() - 1)] if head == "A" else Color(1, 1, 1).lerp(Color(0.85, 0.8, 0.75), rng.randf())
		players.append({
			"role": role, "number": FORMATION_NUMBERS[slot] if slot < FORMATION_NUMBERS.size() else 12 + slot,
			"name": LAST[li][0], "name_ar": LAST[li][1], "first": FIRST[fi][0], "first_ar": FIRST[fi][1],
			"stats": stats, "head": head, "skin_tint": tint,
		})
	return {"info": t, "formation": form, "players": players}


static func overall(squad: Dictionary) -> int:
	var tot := 0
	for p in squad["players"]:
		var s: Dictionary = p["stats"]
		if p["role"] == "GK":
			tot += s["keeping"]
		else:
			tot += (s["pace"] + s["dribbling"] + s["passing"] + s["shooting"] + s["defending"] + s["physical"]) / 6
	return tot / squad["players"].size()
