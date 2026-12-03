class_name Game
extends RefCounted
## Global state (static, survives scene changes): persisted settings, Arabic /
## English strings, the configuration of the next match and scene flow.

const SETTINGS_PATH := "user://settings.cfg"
const MENU_SCENE := "res://scenes/main_menu.tscn"
const MATCH_SCENE := "res://scenes/match.tscn"

const DEFAULTS := {
	"lang": "ar",
	"difficulty": 1,
	"half_minutes": 4,
	"camera": 0,
	"controls_opacity": 0.85,
	"controls_size": 1.0,
	"quality": 1,
	"sfx": 0.9,
	"crowd": 0.8,
	"haptics": true,
	"auto_switch": true,
	"home": 0,
	"away": 1,
	"side": 0,
	"night": false,
}

const STRINGS := {
	"play": ["QUICK MATCH", "مباراة سريعة"],
	"settings": ["SETTINGS", "الإعدادات"],
	"how_to": ["HOW TO PLAY", "طريقة اللعب"],
	"quit": ["QUIT", "خروج"],
	"back": ["BACK", "رجوع"],
	"kick_off": ["KICK OFF", "ابدأ المباراة"],
	"home": ["HOME", "صاحب الأرض"],
	"away": ["AWAY", "الضيف"],
	"you": ["YOU", "أنت"],
	"cpu": ["CPU", "الحاسوب"],
	"difficulty": ["DIFFICULTY", "الصعوبة"],
	"diff_0": ["AMATEUR", "هاوٍ"],
	"diff_1": ["PROFESSIONAL", "محترف"],
	"diff_2": ["WORLD CLASS", "عالمي"],
	"diff_3": ["LEGENDARY", "أسطوري"],
	"half_length": ["HALF LENGTH", "مدة الشوط"],
	"minutes": ["MIN", "دقائق"],
	"time_of_day": ["TIME", "التوقيت"],
	"day": ["DAY", "نهاري"],
	"night": ["NIGHT", "ليلي"],
	"language": ["LANGUAGE", "اللغة"],
	"camera": ["CAMERA", "الكاميرا"],
	"cam_0": ["BROADCAST", "بث تلفزيوني"],
	"cam_1": ["TELE WIDE", "بعيدة"],
	"cam_2": ["CLOSE", "قريبة"],
	"controls_size": ["BUTTON SIZE", "حجم الأزرار"],
	"controls_opacity": ["BUTTON OPACITY", "شفافية الأزرار"],
	"quality": ["GRAPHICS", "الرسومات"],
	"q_0": ["PERFORMANCE", "أداء"],
	"q_1": ["BALANCED", "متوازن"],
	"q_2": ["HIGH QUALITY", "جودة عالية"],
	"sfx": ["EFFECTS VOLUME", "صوت المؤثرات"],
	"crowd": ["CROWD VOLUME", "صوت الجمهور"],
	"haptics": ["VIBRATION", "الاهتزاز"],
	"auto_switch": ["AUTO SWITCH", "تبديل تلقائي"],
	"on": ["ON", "تشغيل"],
	"off": ["OFF", "إيقاف"],
	"resume": ["RESUME", "متابعة"],
	"restart": ["RESTART", "إعادة المباراة"],
	"quit_match": ["QUIT MATCH", "إنهاء المباراة"],
	"paused": ["PAUSED", "إيقاف مؤقت"],
	"continue": ["CONTINUE", "متابعة"],
	"main_menu": ["MAIN MENU", "القائمة الرئيسية"],
	"rematch": ["REMATCH", "مباراة أخرى"],
	"half_time": ["HALF TIME", "نهاية الشوط الأول"],
	"full_time": ["FULL TIME", "نهاية المباراة"],
	"goal": ["GOAL!", "هدف!"],
	"own_goal": ["OWN GOAL", "هدف عكسي"],
	"offside": ["OFFSIDE", "تسلل"],
	"foul": ["FOUL", "خطأ"],
	"free_kick": ["FREE KICK", "ركلة حرة"],
	"penalty": ["PENALTY!", "ركلة جزاء!"],
	"corner": ["CORNER", "ركنية"],
	"goal_kick": ["GOAL KICK", "ركلة مرمى"],
	"throw_in": ["THROW-IN", "رمية تماس"],
	"yellow": ["YELLOW CARD", "بطاقة صفراء"],
	"red": ["RED CARD", "بطاقة حمراء"],
	"save": ["GREAT SAVE", "تصدٍ رائع"],
	"woodwork": ["OFF THE WOODWORK", "في القائم"],
	"added_time": ["ADDED TIME", "الوقت بدل الضائع"],
	"kickoff": ["KICK OFF", "ضربة البداية"],
	"second_half": ["SECOND HALF", "الشوط الثاني"],
	"possession": ["POSSESSION", "الاستحواذ"],
	"shots": ["SHOTS", "التسديدات"],
	"on_target": ["ON TARGET", "على المرمى"],
	"passes": ["PASS ACCURACY", "دقة التمرير"],
	"fouls": ["FOULS", "الأخطاء"],
	"corners": ["CORNERS", "الركنيات"],
	"offsides": ["OFFSIDES", "التسلل"],
	"saves": ["SAVES", "التصديات"],
	"tackles": ["TACKLES WON", "الافتكاك"],
	"cards": ["YELLOW / RED", "صفراء / حمراء"],
	"vs": ["VS", "ضد"],
	"hint_kickoff": ["Press PASS to kick off", "اضغط تمرير لبدء اللعب"],
	"hint_restart": ["Aim with the stick, then PASS / LOB / SHOOT", "صوّب بالعصا ثم مرّر أو ارفع أو سدّد"],
	"loading": ["LOADING", "جارٍ التحميل"],
	"subtitle": ["MOBILE FOOTBALL", "كرة القدم على هاتفك"],
	"how_to_text": [
		"LEFT THUMB: move anywhere on the left half of the screen. The stick is fully analog: push gently to jog, push further to run, and slide past the outer ring to sprint.\n\nATTACK: PASS (tap = short, hold = longer), SHOOT (hold to add power, release to strike), THROUGH (ball into space), LOB (lofted pass; cross from wide areas). Every kick is played the moment you lift your finger. Press a button just before the ball arrives for a first-time pass or shot.\n\nDEFENCE: SWITCH changes player, TACKLE steps in, SLIDE goes to ground, hold PRESS to jockey the attacker.\n\nThe yellow marker shows your player; the arrow at his feet shows exactly where your stick points.",
		"الإبهام الأيسر: حرّك اللاعب من أي مكان في النصف الأيسر من الشاشة. العصا تناظرية بالكامل: ادفع قليلاً للهرولة، وأكثر للجري، واسحب خارج الدائرة للركض السريع.\n\nالهجوم: تمرير (لمسة = قصيرة، ضغط مطوّل = أطول)، تسديد (اضغط مطولاً لزيادة القوة واترك للتسديد)، بينية (كرة في المساحة)، عالية (تمريرة ساقطة، وعرضية من الأطراف). تُنفَّذ كل ركلة لحظة رفع إصبعك. اضغط قبل وصول الكرة لتمريرة أو تسديدة مباشرة.\n\nالدفاع: تبديل لتغيير اللاعب، افتكاك للانقضاض، زحلقة للتدخل الأرضي، واضغط مطولاً على ضغط لمراقبة المهاجم.\n\nالمؤشر الأصفر يحدد لاعبك، والسهم عند قدميه يوضح اتجاه العصا بدقة."],
}

static var settings: Dictionary = DEFAULTS.duplicate()
static var match_cfg: Dictionary = {}
static var last_result: Dictionary = {}
static var _loaded := false


static func tree() -> SceneTree:
	return Engine.get_main_loop() as SceneTree


## loads the saved settings once per run
static func ensure_loaded() -> void:
	if _loaded:
		return
	_loaded = true
	load_settings()


static func load_settings() -> void:
	var cf := ConfigFile.new()
	if cf.load(SETTINGS_PATH) == OK:
		for k in DEFAULTS:
			settings[k] = cf.get_value("settings", k, DEFAULTS[k])
	apply_settings()


static func save_settings() -> void:
	var cf := ConfigFile.new()
	for k in settings:
		cf.set_value("settings", k, settings[k])
	cf.save(SETTINGS_PATH)
	apply_settings()


static func apply_settings() -> void:
	TranslationServer.set_locale(lang())
	var tr := tree()
	if tr == null or tr.root == null:
		return
	var vp: Viewport = tr.root
	match int(settings["quality"]):
		0:
			vp.scaling_3d_scale = 0.72
			vp.msaa_3d = Viewport.MSAA_DISABLED
		1:
			vp.scaling_3d_scale = 0.85
			vp.msaa_3d = Viewport.MSAA_2X
		_:
			vp.scaling_3d_scale = 1.0
			vp.msaa_3d = Viewport.MSAA_4X


static func lang() -> String:
	return String(settings.get("lang", "ar"))


static func is_ar() -> bool:
	return lang() == "ar"


## localised string
static func t(key: String) -> String:
	var e: Array = STRINGS.get(key, [key, key])
	return e[1] if is_ar() else e[0]


static func team_name(i: int) -> String:
	var inf := TeamsDB.info(i)
	return inf["ar"] if is_ar() else inf["en"]


static func ui_font() -> Font:
	return load("res://assets/fonts/Cairo.ttf") if is_ar() else load("res://assets/fonts/Oswald.ttf")


static func start_match(cfg: Dictionary) -> void:
	match_cfg = cfg
	tree().paused = false
	tree().change_scene_to_file(MATCH_SCENE)


static func goto_menu() -> void:
	tree().paused = false
	tree().change_scene_to_file(MENU_SCENE)


## match configuration from the current settings
static func build_match_cfg() -> Dictionary:
	return {
		"home": int(settings["home"]),
		"away": int(settings["away"]),
		"difficulty": int(settings["difficulty"]),
		"half_minutes": float(settings["half_minutes"]),
		"human_team": int(settings["side"]),
		"night": bool(settings["night"]),
		"quality": int(settings["quality"]),
		"lang": lang(),
	}
