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
	"hint_restart": ["Aim with the stick, then PASS or SHOOT (flick PASS up for a lofted ball)", "صوّب بالعصا ثم مرّر أو سدّد (اسحب تمرير للأعلى لكرة عالية)"],
	"loading": ["LOADING", "جارٍ التحميل"],
	"subtitle": ["MOBILE FOOTBALL", "كرة القدم على هاتفك"],
	"how_to_text": [
		"MOVE: put your left thumb anywhere on the left half of the screen. The stick is analog: push gently to jog, further to run; slide past the ring (or hold DASH) to sprint.\n\nBUTTONS: tap or hold a button for its action, or flick your finger off it as you let go for a variant, as in eFootball. Icons and names change between attack and defence.\n\nATTACK\n• PASS: aim with the stick; the longer you hold, the further the ball goes (the white mark on the gauge is the ideal weight for the team-mate you aim at). Flick up / down = lofted pass (a cross from wide), right = driven lofted pass.\n• THROUGH: a ball into a team-mate's run. Flick up / down = lofted through ball, left = driven through ball.\n• SHOOT: hold for power and aim with the stick. Flick up = finesse shot, down = chip.\n• LOFTED / CROSS: a high ball (a cross from wide areas).\n• Every kick is played the moment you let go; press just before the ball arrives for a first-time pass or shot. Control jumps to the receiver as soon as the ball leaves the passer's foot.\n\nDEFENCE\n• SWITCH: to the best-placed player; flick it towards a team-mate to pick him.\n• PRESS (hold): close the attacker down and win the ball. Flick up = team pressure, down = the goalkeeper rushes out.\n• MATCH-UP (hold): jockey the attacker, staying goal-side.\n• SLIDE: sliding tackle; it becomes CLEAR when a loose ball is at your feet.\n\nKEYBOARD: WASD move, J pass, K shoot, L through, I lofted, Shift dash; hold E, Q or F while letting go to flick up, down or sideways.",
		"الحركة: ضع إبهامك الأيسر في أي مكان من النصف الأيسر للشاشة. العصا تناظرية: ادفع قليلاً للهرولة وأكثر للجري، واسحب خارج الحلقة (أو اضغط انطلاق) للركض السريع.\n\nالأزرار: انقر أو اضغط مطولاً على الزر لتنفيذ وظيفته، أو اسحب إصبعك عنه لحظة رفعه لتنفيذ حركة بديلة كما في eFootball. تتغير الرموز والأسماء بين الهجوم والدفاع.\n\nالهجوم\n• تمرير: صوّب بالعصا، وكلما طال الضغط ذهبت الكرة أبعد (العلامة البيضاء على المقياس هي القوة المثالية للزميل الذي تصوّب نحوه). اسحب للأعلى أو للأسفل = تمريرة عالية (عرضية من الأطراف)، لليمين = عالية سريعة.\n• بينية: كرة في مسار انطلاق الزميل. اسحب للأعلى أو للأسفل = بينية عالية، لليسار = بينية سريعة.\n• تسديد: اضغط مطولاً للقوة ووجّه بالعصا. اسحب للأعلى = تسديدة مقوّسة، للأسفل = لوب.\n• عالية / عرضية: كرة مرفوعة (عرضية من الأطراف).\n• تُنفَّذ كل ركلة لحظة رفع إصبعك؛ اضغط قبل وصول الكرة لتمريرة أو تسديدة مباشرة. ينتقل التحكم إلى المستلم فور خروج الكرة من قدم الممرر.\n\nالدفاع\n• تبديل: إلى اللاعب الأنسب؛ اسحب الزر نحو زميل لاختياره.\n• ضغط (مطوّل): الاقتراب من حامل الكرة وافتكاكها. اسحب للأعلى = ضغط جماعي، للأسفل = خروج الحارس.\n• مراقبة (مطوّل): مجاراة المهاجم مع البقاء بينه وبين المرمى.\n• زحلقة: تدخل انزلاقي، ويصبح تشتيتاً عندما تكون الكرة الحرة عند قدميك.\n\nلوحة المفاتيح: WASD للحركة، J تمرير، K تسديد، L بينية، I عالية، Shift انطلاق؛ اضغط E أو Q أو F أثناء ترك الزر للسحب للأعلى أو للأسفل أو جانباً."],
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
