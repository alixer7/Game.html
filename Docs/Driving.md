# Driving model

An arcade car with rules that can be learned. The game computes it itself (`Core/Physics/VehicleSim.cs`, `VehicleContacts.cs`),
not Unity's physics engine: 100 steps per second with five substeps each.

## What the player can use

- **Grip.** Without the brake the car grips and follows the steering, with a turning circle that grows with speed.
- **Drift.** Brake while steering above about 70 km/h and the car starts to slide: a much tighter turn for a moderate loss of
  speed. It keeps sliding for as long as the steering is held.
- **Slipdrive.** On firm ground a fast car can slide without losing speed: above about 290 km/h on asphalt, 220 on plastic. Tap
  the brake while steering, then steer with the slide. Less steering makes it wider and gains speed, more makes it tighter and
  costs some. Below a third of the steering it ends. The HUD shows SLIPDRIVE.
- **Slopes beside the road are road.** Lean on them and a bend takes less speed. Steer gently against the slope and the car
  climbs it and comes back.
- **Walls and ceilings.** An upright asphalt wall holds the car from about 155 km/h, a ceiling only from about 360 km/h.
  Magnetic road holds it at any speed. Below 85 km/h the car comes off a wall by itself instead of crawling along it.
- **Tyres remember.** Ice stays on them for 2.2 seconds (half the grip), water for 2.4 (a third of the grip at high speed). Dirt
  and sand rub them dry three times as fast. The HUD shows it, and the wheels throw flakes or drops for as long as it lasts.
- **Water carries fast cars and stops slow ones.** A pool of 26 metres costs 41 km/h at 160 km/h, but only 15 at 260.
- **Uneven road.** Waves have a rhythm: at the right speed the car goes from crest to crest and loses little. Between the humps
  of a mogul field there are smooth lines.
- **Weight.** Load moves to the outer and the front wheels, crests take grip away, dips give more.
- **Air.** Steering trims the attitude, the brake stops the rotation. Landing straight keeps the speed, landing crooked costs it.
  A bump under the wheels of one side does not throw the car on its roof: roll above 0.8 rad/s dies away within a tenth of a second.
- **Over the edge.** With the wheels of one side over an open edge the car comes back if it is steered back at once and drifts out
  gently (half a degree at 200 km/h); otherwise it falls. A car that lies on its roof, on its side or with its belly on the edge
  is brought back to the checkpoint after 1.1 seconds.
- **Engine gates.** A violet portal switches the engine off, a white one on again. In between, speed is all there is.
- **Brake beats throttle.** The throttle can stay on all the time (it does by itself on touch screens); braking cuts it.

## Slipdrive in numbers

Radius of the slide on asphalt, and what it does to the speed.

| Speed | half the steering | 0.7 of the steering |
|---|---|---|
| 340 km/h | 123 m, holds the speed | 100 m, loses 16 km/h per second |
| 380 km/h | 193 m, gains 8 km/h per second | 155 m, loses 3 |
| 420 km/h | 244 m, gains 7 | 203 m, gains 4 |
| 460 km/h | 300 m, gains 5 | 251 m, gains 3 |

Plain steering at full lock needs 134 m at 350 km/h, 175 m at 400 and 225 m at 450.

## Surfaces

| Surface | Character | Turning radius at full lock: 200 / 300 km/h |
|---|---|---|
| Asphalt | the reference | 56 / 101 m |
| Wet asphalt | like asphalt up to about 200 km/h, then lets go quietly | 55 / 143 m |
| Plastic | bouncy and very grippy | 53 / 97 m |
| Magnetic steel | holds the car on walls and ceilings | 55 / 99 m |
| Dirt | slides early and keeps its speed, brakes badly (149 m from 300 instead of 100) | 61 / 135 m |
| Grass | slow and wide; 316 km/h at most | 100 m, at 250 km/h 160 m |
| Snow | like dirt, forgives less speed | 108 / 248 m |
| Ice | hardly steers; walls and slopes do | 320 m |
| Sand | swallows speed, not above about 177 km/h | |

A drift on asphalt turns within 10 m at 80 km/h, 32 m at 200 (leaving with 174) and 73 m at 300 (leaving with 261).

## Numbers

0 to 100 km/h in 1.6 s, 200 in 4.0 s, 300 in 7.9 s, 400 in 14.7 s. From 300 km/h to a standstill in 100 m. A booster adds 52
km/h, a big one 107. Gravity is 24 m/s², so jumps are short and crisp. A crest throws the car off when it is too tight for the
speed: below a radius of 50 m at 145 km/h, 120 m at 250, 190 m at 360.

## Collisions

The car is heavy. A wall swallows the speed that goes into it and gives little back.

| Impact | What happens |
|---|---|
| Head on at 300 km/h | straight back with 23 km/h, no turn. The first version: 40 km/h back, turned by 49 degrees and spinning |
| 10 degrees at 300 km/h | the car lines up with the wall and keeps 97 % of its speed |
| 20 degrees | keeps 92 % |
| 45 degrees | keeps 75 % |
| Clipping an obstacle by 6 cm | costs 5 % of the speed, the car goes on past it |
| Clipping it by 46 cm | costs 48 % |
| A drop from 10 m | no hop |

- The rebound falls with the share of the speed that hits the wall, friction along the wall is capped.
- Spin only comes from a hard hit far off the middle, never from a frontal one, and it is limited to 2 radians per second.
- After a hit the engine and the steering need a moment to come back, longer after a harder one.
- Fences are one thin sheet, not a wall with an edge on top. Nothing can hook into them, balance on them or be lifted over them.
- `lab crash` tests all of this with thousands of impacts from every angle and speed.

## Always the same

The same input gives the same run, on every device: fixed steps, own trigonometry instead of the one of the platform, no
random numbers, no dependence on the frame rate, and nothing on a track moves. `lab check` proves it bit for bit. The picture is
interpolated between steps.

All constants are in `Core/Physics/VehicleTuning.cs` and `Surfaces.cs`. After changing one, run `lab bench`, `lab crash`,
`lab check`, `lab best` and `lab medals`: stored lines, medal times and ghosts belong to one set of rules.
