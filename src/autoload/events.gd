extends Node
## Global signal bus. Systems communicate through these signals instead of
## holding hard references to each other.

# --- Combat -----------------------------------------------------------------
signal combat_hit(attacker: Node, victim: Node, info: Dictionary)
signal combat_blocked(attacker: Node, defender: Node, info: Dictionary)
signal combat_parried(attacker: Node, defender: Node, info: Dictionary)
signal combatant_died(who: Node, killer: Node)
signal combatant_surrendered(who: Node, to: Node)
signal combatant_arrested(who: Node, by: Node)
signal posture_broken(who: Node)
signal player_damaged(amount: float)
signal player_died()
signal combat_state_changed(in_combat: bool)
signal lock_target_changed(target: Node)
signal attack_started(attacker: Node, move_name: String)
signal fighter_spawned(who: Node)

# --- World / crime ------------------------------------------------------------
signal crime_committed(criminal: Node, kind: String, position: Vector3)
signal alarm_raised(position: Vector3, radius: float)
signal district_entered(district_id: String)
signal landmark_discovered(landmark_id: String)
signal time_period_changed(period: String)
signal weather_changed(kind: String)
signal chunk_loaded(coord: Vector2i)
signal chunk_unloaded(coord: Vector2i)

# --- Missions -----------------------------------------------------------------
signal mission_started(mission_id: String)
signal mission_completed(mission_id: String)
signal mission_failed(mission_id: String, reason: String)
signal objective_updated(text: String)
signal dynamic_event_started(event_id: String, position: Vector3)
signal dynamic_event_finished(event_id: String, success: bool)
signal reputation_changed(value: int, delta: int)
signal reward_granted(text: String)

# --- Player / UI ----------------------------------------------------------------
signal interaction_available(prompt: String, target: Node)
signal interaction_cleared()
signal notify(text: String, kind: String)
signal dialogue_requested(speaker: String, lines: Array)
signal dialogue_finished()
signal mount_changed(rider: Node, mount: Node)
signal settings_changed()
signal controls_layout_changed()
signal game_paused(paused: bool)
signal request_screen_shake(strength: float, duration: float)
signal request_hitstop(duration: float)
