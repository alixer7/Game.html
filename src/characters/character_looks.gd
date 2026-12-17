class_name CharacterLooks
extends RefCounted
## Role-based appearance generator: body archetype, skin, face, outfit, colours.
## Produces strong silhouette diversity (archetypes) plus colour/accessory variety.

const SKIN := [
	Color(0.95, 0.79, 0.66), Color(0.9, 0.7, 0.54), Color(0.83, 0.61, 0.45), Color(0.74, 0.53, 0.37),
	Color(0.64, 0.44, 0.3), Color(0.53, 0.35, 0.23), Color(0.43, 0.28, 0.18),
]
const HAIR := [Color(0.08, 0.06, 0.05), Color(0.16, 0.1, 0.06), Color(0.28, 0.17, 0.09), Color(0.42, 0.26, 0.13)]
const WHITE_HAIR := [Color(0.9, 0.9, 0.88), Color(0.78, 0.77, 0.75), Color(0.62, 0.6, 0.58)]
const CLOTH_LIGHT := [Color(0.96, 0.94, 0.89), Color(0.93, 0.88, 0.78), Color(0.88, 0.82, 0.7), Color(0.96, 0.92, 0.84)]
const CLOTH_RICH := [
	Color(0.62, 0.17, 0.2), Color(0.25, 0.52, 0.55), Color(0.24, 0.33, 0.6), Color(0.47, 0.3, 0.55),
	Color(0.78, 0.55, 0.18), Color(0.45, 0.47, 0.24), Color(0.82, 0.45, 0.5), Color(0.55, 0.32, 0.2),
	Color(0.3, 0.45, 0.32), Color(0.85, 0.66, 0.42), Color(0.68, 0.38, 0.55),
]
const CLOTH_DARK := [Color(0.22, 0.18, 0.16), Color(0.28, 0.22, 0.2), Color(0.2, 0.2, 0.24), Color(0.32, 0.25, 0.18)]

static func pick(rng: RandomNumberGenerator, arr: Array) -> Variant:
	return arr[rng.randi() % arr.size()]

static func _face(rng: RandomNumberGenerator, d: Dictionary) -> void:
	d["eye_size"] = rng.randf_range(0.9, 1.15)
	d["nose"] = rng.randf_range(0.8, 1.35)
	d["jaw"] = rng.randf_range(0.9, 1.12)
	d["smile"] = rng.randf_range(0.3, 1.4)
	d["mouth_w"] = rng.randf_range(0.8, 1.2)
	d["brow_thick"] = rng.randf_range(0.8, 1.4)
	d["brow_tilt"] = rng.randf_range(-0.2, 0.25)

static func make(role: String, seed_value: int) -> Dictionary:
	var rng := RandomNumberGenerator.new()
	rng.seed = seed_value
	var d := {"role": role, "seed": seed_value}
	d["skin"] = pick(rng, SKIN)
	d["hair_col"] = pick(rng, HAIR)
	d["shoe_col"] = Color(0.38, 0.24, 0.14).lerp(Color(0.2, 0.14, 0.1), rng.randf())
	_face(rng, d)
	var arch := "average"
	match role:
		"hero":
			arch = "hero"
			d.merge({"top": "tunic", "top_col": Color(0.93, 0.9, 0.82), "trim_col": Color(0.32, 0.5, 0.52),
				"vest": true, "vest_col": Color(0.26, 0.52, 0.53), "pants": "sirwal", "pants_col": Color(0.9, 0.86, 0.76),
				"sash_col": Color(0.55, 0.33, 0.18), "headwear": "turban", "headwear_col": Color(0.93, 0.9, 0.83),
				"beard": "short", "hair": "short", "bag": true, "skin": Color(0.83, 0.61, 0.45),
				"hair_col": Color(0.14, 0.09, 0.06), "eye_size": 1.05, "smile": 1.1, "nose": 1.0, "brow_thick": 1.2}, true)
		"merchant":
			arch = pick(rng, ["stout", "stout", "average", "slender"])
			d.merge({"top": "robe", "top_col": pick(rng, CLOTH_LIGHT), "vest": rng.randf() < 0.7, "vest_col": pick(rng, CLOTH_RICH),
				"sash_col": pick(rng, CLOTH_RICH), "headwear": pick(rng, ["turban", "turban", "cap", "turban_big"]),
				"headwear_col": pick(rng, CLOTH_LIGHT + CLOTH_RICH), "beard": pick(rng, ["full", "short", "short", "none"]),
				"mustache": true, "pants": "sirwal"}, true)
		"citizen_m":
			arch = pick(rng, ["average", "average", "average", "average", "slender", "slender", "stout", "brute", "average", "dwarf"])
			var robe := rng.randf() < 0.6
			d.merge({"top": "robe" if robe else "tunic", "top_col": pick(rng, CLOTH_LIGHT) if rng.randf() < 0.65 else pick(rng, CLOTH_RICH),
				"vest": rng.randf() < 0.4, "vest_col": pick(rng, CLOTH_RICH), "sash_col": pick(rng, CLOTH_RICH) if rng.randf() < 0.6 else Color(0, 0, 0, 0),
				"headwear": pick(rng, ["kufiya", "turban", "cap", "none", "kufiya"]), "headwear_col": pick(rng, CLOTH_LIGHT),
				"beard": pick(rng, ["short", "full", "none", "goatee", "short"]), "pants": "sirwal", "pants_col": pick(rng, CLOTH_LIGHT)}, true)
		"citizen_f":
			arch = "woman" if rng.randf() < 0.8 else pick(rng, ["stout", "slender"])
			d.merge({"top": "dress", "top_col": pick(rng, CLOTH_RICH + CLOTH_LIGHT), "trim_col": pick(rng, CLOTH_RICH),
				"headwear": "hijab", "headwear_col": pick(rng, CLOTH_RICH + CLOTH_LIGHT), "beard": "none", "hair": "none",
				"pants": "plain", "blush": true, "eye_size": rng.randf_range(1.0, 1.2), "sash_col": Color(0, 0, 0, 0) if rng.randf() < 0.6 else pick(rng, CLOTH_RICH)}, true)
		"child":
			arch = "child"
			var girl := rng.randf() < 0.5
			d.merge({"top": "dress" if girl else "tunic", "top_col": pick(rng, CLOTH_RICH), "pants": "sirwal", "pants_col": pick(rng, CLOTH_LIGHT),
				"headwear": "hijab" if girl and rng.randf() < 0.7 else ("cap" if rng.randf() < 0.3 else "none"),
				"headwear_col": pick(rng, CLOTH_RICH), "hair": "curly" if rng.randf() < 0.5 else "short", "beard": "none",
				"eye_size": 1.25, "blush": true, "smile": 1.5, "vest": rng.randf() < 0.4, "vest_col": pick(rng, CLOTH_RICH),
				"sleeves": "short" if rng.randf() < 0.4 else "long"}, true)
		"elder":
			arch = pick(rng, ["elder", "elder", "dwarf", "stout"])
			d.merge({"top": "robe", "top_col": pick(rng, CLOTH_LIGHT + CLOTH_RICH), "hair_col": pick(rng, WHITE_HAIR),
				"beard": pick(rng, ["long", "full", "long"]), "headwear": pick(rng, ["turban", "turban_big", "cap"]),
				"headwear_col": pick(rng, CLOTH_LIGHT), "vest": rng.randf() < 0.5, "vest_col": pick(rng, CLOTH_RICH), "brow_thick": 1.5, "nose": 1.3}, true)
			d["beard_col"] = d.hair_col
			d["brow_col"] = d.hair_col
		"scholar":
			arch = pick(rng, ["slender", "average", "elder"])
			d.merge({"top": "coat", "top_col": pick(rng, [Color(0.3, 0.32, 0.45), Color(0.4, 0.28, 0.42), Color(0.25, 0.4, 0.4)]),
				"trim_col": Color(0.78, 0.62, 0.3), "headwear": "turban_big", "headwear_col": Color(0.95, 0.94, 0.9),
				"beard": pick(rng, ["long", "full"]), "hair_col": pick(rng, WHITE_HAIR + HAIR)}, true)
			d["beard_col"] = d.hair_col
		"farmer":
			arch = pick(rng, ["average", "slender", "stout", "dwarf"])
			d.merge({"top": "tunic", "top_col": pick(rng, [Color(0.7, 0.6, 0.45), Color(0.55, 0.48, 0.35), Color(0.62, 0.52, 0.38)]),
				"pants": "sirwal", "pants_col": Color(0.6, 0.52, 0.4), "headwear": pick(rng, ["kufiya", "headband", "none"]),
				"headwear_col": pick(rng, CLOTH_LIGHT), "beard": pick(rng, ["short", "full", "none"]), "sleeves": "short", "sash_col": Color(0.45, 0.3, 0.2)}, true)
		"guard":
			arch = pick(rng, ["average", "hero", "brute", "slender"])
			d.merge({"top": "armor", "top_col": Color(0.3, 0.45, 0.5), "trim_col": Color(0.3, 0.45, 0.5), "pants": "sirwal",
				"pants_col": Color(0.85, 0.82, 0.75), "sash_col": Color(0.28, 0.5, 0.52), "headwear": "helmet",
				"beard": pick(rng, ["short", "full", "none"]), "mustache": true}, true)
		"soldier":
			arch = pick(rng, ["average", "hero", "brute"])
			d.merge({"top": "armor", "top_col": Color(0.3, 0.45, 0.5), "pants": "sirwal", "pants_col": Color(0.8, 0.78, 0.7),
				"sash_col": Color(0.85, 0.7, 0.3), "headwear": "helmet", "beard": pick(rng, ["short", "full"])}, true)
		"bandit":
			arch = pick(rng, ["average", "slender", "brute", "stout", "average"])
			d.merge({"top": pick(rng, ["tunic", "tunic", "coat"]), "top_col": pick(rng, CLOTH_DARK), "trim_col": Color(0.55, 0.2, 0.15),
				"vest": rng.randf() < 0.6, "vest_col": Color(0.35, 0.22, 0.14), "pants": "sirwal", "pants_col": pick(rng, CLOTH_DARK),
				"sash_col": Color(0.6, 0.15, 0.15), "headwear": "hood", "headwear_col": pick(rng, [Color(0.22, 0.17, 0.15), Color(0.45, 0.12, 0.12), Color(0.3, 0.25, 0.2)]),
				"mask": rng.randf() < 0.7, "beard": pick(rng, ["short", "full", "none"]), "brow_tilt": 0.6, "smile": -0.6, "sleeves": "short"}, true)
		"thief":
			arch = pick(rng, ["slender", "average", "dwarf"])
			d.merge({"top": "tunic", "top_col": Color(0.35, 0.3, 0.25), "pants": "sirwal", "pants_col": Color(0.3, 0.26, 0.22),
				"headwear": "hood", "headwear_col": Color(0.3, 0.25, 0.22), "mask": true, "beard": "none", "brow_tilt": 0.5, "smile": -0.2, "sleeves": "short"}, true)
		"invader":
			arch = pick(rng, ["brute", "hero", "average"])
			d.merge({"top": "armor", "top_col": Color(0.35, 0.18, 0.15), "pants": "plain", "pants_col": Color(0.25, 0.2, 0.18),
				"sash_col": Color(0.15, 0.12, 0.1), "headwear": "helmet", "beard": pick(rng, ["full", "short"]), "brow_tilt": 0.5, "smile": -0.4}, true)
		"noble":
			arch = pick(rng, ["average", "stout", "slender"])
			d.merge({"top": "coat", "top_col": pick(rng, [Color(0.55, 0.14, 0.2), Color(0.2, 0.3, 0.55), Color(0.4, 0.22, 0.5)]),
				"trim_col": Color(0.85, 0.68, 0.3), "headwear": "turban_big", "headwear_col": Color(0.96, 0.95, 0.9), "turban_gem": true,
				"beard": pick(rng, ["full", "short"]), "sash_col": Color(0.85, 0.68, 0.3)}, true)
		_:
			arch = "average"
	if not d.has("top_col"):
		d["top_col"] = pick(rng, CLOTH_LIGHT)
	if not d.has("trim_col"):
		d["trim_col"] = (d.top_col as Color).darkened(0.2) if rng.randf() < 0.5 else pick(rng, CLOTH_RICH)
	if not d.has("sash_col"):
		d["sash_col"] = Color(0, 0, 0, 0)
	if arch == "elder" or role == "elder":
		d["cane"] = rng.randf() < 0.6
	d["archetype"] = arch
	# body overrides for extra variety within an archetype
	var body := HumanoidRig.archetype(arch)
	body["height"] = float(body.height) * rng.randf_range(0.95, 1.05)
	body["girth"] = clampf(float(body.girth) + rng.randf_range(-0.12, 0.15), 0.0, 1.0)
	if role == "hero":
		body = HumanoidRig.archetype("hero")
	d["body"] = body
	d["girth"] = body.girth
	return d
