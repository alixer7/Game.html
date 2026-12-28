# Driving model

An arcade car with rules that can be learned. The game computes it itself (`Core/Physics/VehicleSim.cs`, `VehicleContacts.cs`),
not Unity's physics engine: 100 steps per second with five substeps each.

Since version 0.3 the numbers follow the car of the Summer 2026 campaign, as its record runs show it: how fast it gains speed, how
tight it turns, what a slide costs and what lifting does, per ground and speed. `lab bench tm` prints ours next to theirs. The rules
and the code are our own.

## What the player can use

- **Grip.** Without the brake the car grips and follows the steering, with a turning circle that grows with speed.
- **Lift.** Nothing held, the car slows by a third of its speed per second and still grips: the gentle way to tighten a line.
- **Drift.** Brake while steering above about 60 km/h and the car starts to slide: a much tighter turn for a moderate loss of
  speed. It keeps sliding for as long as the steering is held. Loose ground slides from steering alone.
- **Slipdrive.** At high speed a shallow slide costs nothing and even pulls: on asphalt from about 360 km/h, on plastic from 250,
  on earth, grass and snow it softens every fast slide. Hold a third to two thirds of the steering. The HUD shows SLIPDRIVE.
- **Slopes beside the road are road.** Lean on them and a bend takes less speed. Steer gently against the slope and the car
  climbs it and comes back.
- **Walls and ceilings.** An upright asphalt wall holds the car from about 155 km/h, a ceiling only from about 360 km/h.
  Magnetic road holds it at any speed, over crests too. Below 85 km/h the car comes off a wall by itself instead of crawling along it.
- **Open land is road too.** Lawns, earth, snow and squares beside a road can be driven on. Only wild ground outside a venue is
  slow (`Surf.Wild`); whoever stays there is brought back.
- **Tyres remember.** Ice stays on them for 2.2 seconds (half the grip), water for 2.4 (a third of the grip at high speed). Dirt
  and sand rub them dry three times as fast. The HUD shows it, and the wheels throw flakes or drops for as long as it lasts.
- **Water carries fast cars and stops slow ones.** From 180 km/h on a car begins to skim, at 260 it glides across. A slow car wades
  and always gets out again. Deep water brings it back to the checkpoint.
- **Uneven road.** Waves have a rhythm: at the right speed the car goes from crest to crest and loses little. Between the humps
  of a mogul field there are smooth lines.
- **Weight.** Load moves to the outer and the front wheels, crests take grip away, dips give more. Slowing down helps the car turn.
- **Air.** Steering trims the attitude, the brake stops the rotation. Landing straight keeps the speed, landing crooked costs it.
  A bump under the wheels of one side does not throw the car on its roof: roll above 0.8 rad/s dies away within a tenth of a second.
- **Over the edge.** With the wheels of one side over an open edge the car comes back if it is steered back at once and drifts out
  gently (half a degree at 200 km/h); otherwise it falls. A car that lies on its roof, on its side or with its belly on the edge
  is brought back to the checkpoint after 1.1 seconds.
- **Engine gates.** A violet portal switches the engine off, a white one on again. In between speed is all there is: about 12 % of it
  is lost per kilometre on the level, more in every bend, and climbing by h metres costs what falling by h would give. A car that comes
  to a stop there is brought back to the checkpoint and gets the speed that the next part needs.
- **Brake beats throttle.** The throttle can stay on all the time (it does by itself on touch screens); braking cuts it.

## Surfaces

| Surface | Character | Turning radius at full lock: 200 / 300 / 400 km/h | 0 to 300 km/h |
|---|---|---|---|
| Asphalt | the reference: grips as long as it is not provoked | 54 / 97 / 143 m | 7.7 s |
| Wet asphalt | like asphalt up to about 220 km/h, then lets go quietly | 53 / 140 / 256 m | 8.2 s |
| Plastic | fastest, always a little loose, bounces on uneven ground | 65 / 132 / 223 m | 7.3 s |
| Magnetic steel | holds the car on walls and ceilings, bends cost a little more | 53 / 96 / 142 m | 7.7 s |
| Dirt | slides from steering alone, pulls almost like asphalt | 63 / 123 / 199 m | 8.3 s |
| Grass | a tenth wider than dirt, takes longer to bite again | 71 / 140 / 230 m | 8.9 s |
| Snow | half way to ice: long, wide slides that cost little | 94 / 195 / 332 m | 9.8 s |
| Ice | the body turns at once, the path hardly; set the car sideways and let it push itself round | 201 / 350 / 496 m | 18.3 s |
| Sand | swallows speed, not above about 190 km/h | 92 / 212 / 388 m | |

A drift (brake while steering) on asphalt turns within 32 m at 200 km/h and 67 m at 300.

## Slides at speed

Radius of a held slide and what it does to the speed, next to gripping round the same bend. From these numbers a driver decides
whether to slide.

| Ground, speed | a third of the steering | half | 0.7 | all |
|---|---|---|---|---|
| Asphalt, 380 km/h | grips | 161 m, +20 km/h per second (gripping +17) | 135 m, +14 (+15) | 102 m, -24 |
| Asphalt, 460 km/h | grips | 223 m, +14 (+12) | 190 m, +10 (+10) | 158 m, -7 |
| Plastic, 300 km/h | 175 m, +29 (+22) | 147 m, +23 (+21) | 138 m, +13 (+20) | 122 m, -6 |
| Plastic, 380 km/h | 249 m, +28 (+20) | 221 m, +23 (+19) | 214 m, +18 (+19) | 195 m, -3 |

## Numbers

0 to 100 km/h in 1.5 s, 200 in 3.9 s, 300 in 7.7 s, 400 in 12.0 s, 500 in 17.7 s. The engine pulls almost evenly from 230 to 400
km/h: lost speed comes back at 25 km/h per second. Braking from 300 km/h takes 85 m on asphalt, 121 on dirt, 158 on snow and 409
on ice. A booster adds 52 km/h, a big one 107. Gravity is 24 m/s², so jumps are short and crisp. A crest throws the car off when it
is too tight for the speed: below a radius of 50 m at 145 km/h, 120 m at 250, 190 m at 360.

## Collisions

The car is heavy. A wall swallows the speed that goes into it and gives little back.

| Impact | What happens |
|---|---|
| Head on at 300 km/h | straight back with 23 km/h, no turn. The first version: 40 km/h back, turned by 49 degrees and spinning |
| 10 degrees at 300 km/h | the car lines up with the wall and keeps 99 % of its speed |
| 20 degrees | keeps 93 % |
| 30 degrees | keeps 87 % |
| 45 degrees | keeps 73 % |
| 75 degrees | back with 6 km/h, turned by 2.5 degrees |
| A flat landing from 2 to 20 m at 270 km/h | the springs swallow it: no second flight |

- The rebound falls with the share of the speed that hits the wall, friction along the wall is capped.
- Spin only comes from a hard hit far off the middle, never from a frontal one, and it is limited to 2 radians per second.
- After a hit the engine and the steering need a moment to come back, longer after a harder one.
- Fences are one thin sheet, not a wall with an edge on top. Nothing can hook into them, balance on them or be lifted over them.
- `lab crash` tests all of this with thousands of impacts from every angle and speed.

## Back on the track

The race keeps its own rules in `Core/Race/RaceSim.cs`. A car is brought back to the last checkpoint after 1.1 s on its roof, 0.3 s in
deep water, 0.8 s on wild ground far from the route, or when it missed a checkpoint by 25 m. The first time it gets the speed it passed
the checkpoint with, so that a small mistake costs little, unless it was sliding there by more than 28°. If it fails again at once, it starts clean and slower, with a speed at which
the next part can always be driven (`Road.Launch`). Where a leap follows within 260 m the builder raises that speed by itself until the
leap can be made (`TrackBuilder.SendOff`), and it never counts on a booster that does not reach across the whole road.

## Always the same

The same input gives the same run, on every device: fixed steps, own trigonometry instead of the one of the platform, no
random numbers, no dependence on the frame rate, and nothing on a track moves. `lab check` proves it bit for bit. The picture is
interpolated between steps.

All constants are in `Core/Physics/VehicleTuning.cs` and `Surfaces.cs`. After changing one, run `lab bench`, `lab bench tm`,
`lab crash`, `lab check`, `lab best` and `lab medals`: stored lines, medal times and ghosts belong to one set of rules.
