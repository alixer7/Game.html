class_name MatchAudio
extends Node
## Match sound: stadium ambience whose intensity follows the danger of the play,
## crowd reactions (goal roar, "ooh" at near misses / saves / the woodwork),
## positional ball contacts, the referee's whistle, the net and the posts.

const DIR := "res://assets/audio/"

var m: Match
var amb: AudioStreamPlayer
var cheer: AudioStreamPlayer
var ooh: AudioStreamPlayer
var whistle: AudioStreamPlayer
var pool: Array = []          # AudioStreamPlayer3D for ball sounds
var _pool_i := 0
var _streams := {}
var _excite := 0.0
var _sfx_db := 0.0
var _crowd_db := 0.0
var _last_bounce := 0.0
var _last_ooh := -10.0


func setup(p_match: Match) -> void:
	m = p_match
	process_mode = Node.PROCESS_MODE_PAUSABLE
	_sfx_db = linear_to_db(maxf(0.001, float(Game.settings.get("sfx", 0.9))))
	_crowd_db = linear_to_db(maxf(0.001, float(Game.settings.get("crowd", 0.8))))
	for n in ["kick_soft", "kick_mid", "kick_hard", "bounce", "whistle_short", "whistle_long", "whistle_end", "whistle_half", "net", "post"]:
		_streams[n] = load(DIR + n + ".wav")
	for n in ["crowd_ambience", "crowd_cheer", "crowd_ooh"]:
		_streams[n] = load(DIR + n + ".ogg")
	var a: AudioStreamOggVorbis = _streams["crowd_ambience"]
	if a != null:
		a.loop = true
	amb = _player(a, _crowd_db - 6.0)
	amb.play()
	cheer = _player(_streams["crowd_cheer"], _crowd_db)
	ooh = _player(_streams["crowd_ooh"], _crowd_db - 3.0)
	whistle = _player(null, _sfx_db - 2.0)
	for i in 6:
		var p := AudioStreamPlayer3D.new()
		p.unit_size = 22.0
		p.max_db = 3.0
		p.attenuation_model = AudioStreamPlayer3D.ATTENUATION_INVERSE_DISTANCE
		p.doppler_tracking = AudioStreamPlayer3D.DOPPLER_TRACKING_DISABLED
		add_child(p)
		pool.append(p)
	m.match_event.connect(_on_event)


func _player(stream: AudioStream, db: float) -> AudioStreamPlayer:
	var p := AudioStreamPlayer.new()
	p.stream = stream
	p.volume_db = db
	add_child(p)
	return p


func _process(delta: float) -> void:
	if m == null:
		return
	# excitement: the closer the ball to a goal (and in play), the louder the crowd
	var b := m.ball.position
	var target := 0.0
	if m.phase == Match.Phase.PLAYING:
		var dgoal := Pitch.HALF_LENGTH - absf(b.x)
		target = clampf(1.0 - dgoal / 30.0, 0.0, 1.0) * clampf(1.0 - absf(b.z) / 40.0, 0.3, 1.0)
	elif m.phase == Match.Phase.GOAL:
		target = 1.0
	_excite = lerpf(_excite, target, clampf(delta * 0.8, 0.0, 1.0))
	if m.stadium != null and m.stadium.bowl != null:
		m.stadium.bowl.set_excitement(1.0 if m.phase == Match.Phase.GOAL else _excite * 0.55)
	amb.volume_db = _crowd_db - 9.0 + _excite * 7.0
	amb.pitch_scale = 1.0 + _excite * 0.04


func _ball_sound(name: String, pos: Vector3, db := 0.0, pitch := 1.0) -> void:
	var p: AudioStreamPlayer3D = pool[_pool_i]
	_pool_i = (_pool_i + 1) % pool.size()
	p.stream = _streams[name]
	p.global_position = pos
	p.volume_db = _sfx_db + db
	p.pitch_scale = pitch * randf_range(0.95, 1.05)
	p.play()


func _whistle(name: String) -> void:
	whistle.stream = _streams[name]
	whistle.play()


func _ooh() -> void:
	if m.ball.sim_time - _last_ooh < 2.5:
		return
	_last_ooh = m.ball.sim_time
	ooh.pitch_scale = randf_range(0.95, 1.05)
	ooh.play()


func _on_event(kind: String, data: Dictionary) -> void:
	match kind:
		"kick":
			var spd := float(data.get("speed", 10.0))
			var nm := "kick_soft" if spd < 12.0 else ("kick_mid" if spd < 21.0 else "kick_hard")
			_ball_sound(nm, m.ball.position, 0.0 if spd > 12.0 else -3.0)
		"touch", "claim":
			_ball_sound("kick_soft", m.ball.position, -11.0, 1.15)
		"block", "deflection", "fingertips", "heavy_touch":
			_ball_sound("kick_mid", m.ball.position, -4.0, 0.9)
		"bounce":
			var s := float(data.get("strength", 0.0))
			if s > 2.5 and m.ball.sim_time - _last_bounce > 0.12:
				_last_bounce = m.ball.sim_time
				_ball_sound("bounce", m.ball.position, clampf(-14.0 + s * 1.2, -14.0, 0.0))
		"whistle":
			var k: String = data.get("kind", "")
			_whistle("whistle_long" if k in ["free_kick", "penalty", "offside"] else "whistle_short")
		"kickoff":
			_whistle("whistle_short")
		"whistle_end":
			_whistle("whistle_half" if int(data.get("half", 1)) == 1 else "whistle_end")
		"goal":
			cheer.play()
			_excite = 1.0
		"net":
			_ball_sound("net", m.ball.position, -2.0)
		"woodwork":
			_ball_sound("post", m.ball.position, 2.0)
			_ooh()
		"save":
			_ooh()
		"shot":
			pass


func set_paused(p: bool) -> void:
	for c in get_children():
		if c is AudioStreamPlayer:
			(c as AudioStreamPlayer).stream_paused = p
		elif c is AudioStreamPlayer3D:
			(c as AudioStreamPlayer3D).stream_paused = p
