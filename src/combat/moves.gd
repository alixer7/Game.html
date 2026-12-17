class_name Moves
extends RefCounted
## Attack definitions. Timing (hit window, combo, end) comes from the animation
## frame data in HumanoidAnims.META; this table adds the gameplay numbers.
##
##   dmg          health damage on a clean hit
##   posture      posture damage on a clean hit
##   blk_posture  posture damage to a blocker
##   blk_stamina  stamina drained from a blocker
##   stamina      cost for the attacker
##   chip         fraction of dmg that still goes through a block
##   armor        [from, to] hyper-armour window (not interrupted by light hits)
##   track        max turn rate (deg/s) toward the target during the windup
##   react        reaction on clean hit: "hit" (directional), "stagger", "knockdown"
##   feint        can be cancelled with block during the windup
##   unblockable  kick: breaks guard instead of being blocked

const DATA := {
	"atk_l1": {"dmg": 16.0, "posture": 12.0, "blk_posture": 14.0, "blk_stamina": 10.0, "stamina": 11.0, "chip": 0.0, "track": 540.0, "react": "hit", "next": "atk_l2", "heavy_next": "atk_h1"},
	"atk_l2": {"dmg": 16.0, "posture": 12.0, "blk_posture": 14.0, "blk_stamina": 10.0, "stamina": 11.0, "chip": 0.0, "track": 540.0, "react": "hit", "next": "atk_l3", "heavy_next": "atk_h1"},
	"atk_l3": {"dmg": 22.0, "posture": 20.0, "blk_posture": 22.0, "blk_stamina": 14.0, "stamina": 14.0, "chip": 0.05, "track": 420.0, "react": "hit", "next": "atk_l1", "heavy_next": "atk_h3"},
	"atk_lt": {"dmg": 15.0, "posture": 10.0, "blk_posture": 12.0, "blk_stamina": 9.0, "stamina": 10.0, "chip": 0.0, "track": 600.0, "react": "hit", "next": "atk_l2", "heavy_next": "atk_h2"},
	"atk_h1": {"dmg": 30.0, "posture": 34.0, "blk_posture": 34.0, "blk_stamina": 24.0, "stamina": 24.0, "chip": 0.12, "armor": [0.3, 0.6], "track": 300.0, "react": "stagger", "feint": true, "next": "atk_l1", "heavy_next": "atk_h3"},
	"atk_h2": {"dmg": 28.0, "posture": 28.0, "blk_posture": 30.0, "blk_stamina": 22.0, "stamina": 22.0, "chip": 0.1, "armor": [0.3, 0.56], "track": 360.0, "react": "stagger", "feint": true, "next": "atk_l2", "heavy_next": "atk_h1"},
	"atk_h3": {"dmg": 36.0, "posture": 44.0, "blk_posture": 42.0, "blk_stamina": 28.0, "stamina": 28.0, "chip": 0.15, "armor": [0.3, 0.64], "track": 260.0, "react": "knockdown", "feint": true, "next": "atk_l1", "heavy_next": "atk_h1"},
	"kick": {"dmg": 5.0, "posture": 26.0, "blk_posture": 60.0, "blk_stamina": 30.0, "stamina": 16.0, "chip": 0.0, "track": 420.0, "react": "hit", "unblockable": true, "next": "atk_l1", "heavy_next": "atk_h1"},
	"riposte": {"dmg": 48.0, "posture": 40.0, "blk_posture": 40.0, "blk_stamina": 30.0, "stamina": 6.0, "chip": 0.0, "track": 720.0, "react": "knockdown", "critical": true, "next": "atk_l1", "heavy_next": "atk_h1"},
	"ride_slash_l": {"dmg": 24.0, "posture": 30.0, "blk_posture": 30.0, "blk_stamina": 20.0, "stamina": 12.0, "chip": 0.1, "track": 0.0, "react": "stagger"},
	"ride_slash_r": {"dmg": 24.0, "posture": 30.0, "blk_posture": 30.0, "blk_stamina": 20.0, "stamina": 12.0, "chip": 0.1, "track": 0.0, "react": "stagger"},
}

static func get_move(move_name: String) -> Dictionary:
	var d: Dictionary = (DATA.get(move_name, {}) as Dictionary).duplicate()
	d.merge(HumanoidAnims.META.get(move_name, {}))
	d["name"] = move_name
	return d

static func is_heavy(move_name: String) -> bool:
	return move_name.begins_with("atk_h")
