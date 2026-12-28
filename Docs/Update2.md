# Update 2: plan and progress

Working memory of the second major update. The request stands word for word at the top of `Requirements.md`; the research behind it, its
principles and the rules S1 to S14 are in `Summer2026.md`. Tick things off here, newest findings at the end.

## Audit of the fourteen existing tracks (measured with `lab measure`)

Left the range of the 25 campaign tracks (10 / 50 / 90 %), right our tracks before the update.

| Figure | Campaign | Ours, arena | Ours, World Tour | What it means |
| --- | --- | --- | --- | --- |
| On ground or embankment (%) | 32 / 71 / 90 | 0 to 8 | 100, 90, 40, 93, 0, 0 | ten of fourteen tracks stand on stilts from start to finish |
| Drivable width, 90 % value (m) | 24 / 232 / 264 | 24 to 32 | 24 to 32 | there is no open place on any track |
| Drivable width, median (m) | 24 / 64 / 156 | 16 to 24 | 16 to 24 | one is always in a lane |
| Braking (%) | 0.4 / 1.8 / 7 | 2 to 35 | 5 to 41 | bends are too tight for the speed that arrives |
| Wheel held over half its lock (%) | 37 / 52 / 78 | 18 to 43 | 10 to 46 | bends do not use the car's steering |
| Wheel still for over a second (%) | 0 / 8 / 16 | 9 to 31 | 11 to 39 | empty stretches |
| Longest pause (s) | 2.1 / 2.9 / 3.7 | 2.3 to 4.0 | 2.4 to 5.6 | same |
| Slope over 5° (%) | 17 / 30 / 49 | 7 to 24 | 14 to 33 | the arena is flat |
| Climb and drop per km (m) | 48 / 113 / 177 | 34 to 119 | 62 to 111 | same |
| Ingredients per bend | 1.2 / 2.0 / 2.5 | 1.0 to 1.9 | 1.0 to 2.2 | half of the bends only turn |
| Seconds per checkpoint | 3.6 / 4.5 / 5.4 | 3.8 to 5.8 | 5.0 to 6.5 | too few on the World Tour |

What was already right: density of events, surfaces and their changes, height range, share between two barriers, sliding.

**What to correct, track by track** (places from `lab measure <track> detail`)

| Track | Findings |
| --- | --- |
| Kickoff | on stilts throughout; the first bend asks for 0.5 s of brake on the easiest track; 3.2 s of nothing on the long wall; bend at 1,165 m only turns |
| Clay Court | 18 % braking: three brakes in the canyon, 1.2 s before the cliff exit, 1.9 s into the pit; two plain S bends |
| Patchwork | on stilts; four of nine bends only turn (checkers, tilt); 2.6 s of nothing in the ring; hairpin needs 1.6 s of brake |
| Wallflower | narrowest of all (16 m); no slope; bends consist of walls only |
| Cold Shoulder | 35 % braking, most of it a dragged brake in the bob run, 3.8 s without an event there; three plain links |
| Undertow | three pauses of 2.8 to 4.0 s (splash, pipe, pond); almost no slope or bank outside the pipe |
| Needlework | flat (7 % slope, 37 m/km); five pauses up to 3.9 s; two brakes of 2.6 and 3.3 s from 326 and 449 km/h |
| Zenith | 20 % braking, 2.4 s of it on the stairs; two plain bends; narrow |
| First Light | good base: on the ground throughout. Median width 16 m between sea and rails; brakes in small bites on the terraces |
| Red Ribbon | 22 % braking, long brakes before switchbacks and ford; good grounds and flights |
| Neon Tide | starts with two 40 m bends that need 1.3 s of brake; 56 % between two barriers; 3.0 s of nothing on the crane wall |
| Whiteout | 41 % braking, most of it a dragged brake on ice; 39 % with a still wheel; checkpoints 6.5 s apart |
| Skyhook | pauses of 4.7 and 5.6 s; five plain bends; 1.0 ingredients per bend; checkpoints 5.6 s apart |
| Crown | two brakes of 1.2 and 1.8 s; 3.5 s of nothing at the fountain; everything narrow |

## Plan

- [x] **Physics benchmark**: acceleration, turning and slowing of the campaign's cars per ground, taken from the replays; compared with ours
  (`lab bench tm`), retuned. Left: documents, an optional pedal for lifting, renewed lines and medals once all tracks stand.
- [x] **Ground**: a sculpted, drivable height field per track (hills, terraces, basins, banks), smooth for the wheels, with painted grounds whose
  edges are exact for eye and tyre (`Core/Land`: `Ground`, `Area`, `Vale`, `Road.Land`).
- [x] **Decks**: squares, roofs, terraces and ramps of any outline (`Block`, `Deck`, `Ramp`).
- [x] **Guides**: routes over open ground without a lane (`Trace`); race rules, line search and simulated drivers understand them.
- [x] **Architecture**: venues designed as one composition (`Stadium`, `Venue`, `Scenery.Works`, `.Halls`, `.Basalt`, `.Alpine`), a landmark each.
- [ ] **New tracks**: series "Open Grounds", see below. All ten built; longer line searches and the last measurements are left.
- [ ] **Corrections** of the fourteen existing tracks after the table above.
- [ ] **Validation**: `measure`, `grade`, `crowd`, `crash`, drawing cost, phone player; medals, ghosts, documents; version 0.3 to the owner.

## The new tracks

| | Track | Idea | Place and landmark | Grounds |
| --- | --- | --- | --- | --- |
| 1 | Meadow Line | the grass is road, too: bends whose best line leaves the paving | a meadow of hills in the stadium | asphalt, grass, dirt |
| 2 | Quarry Court | terraces as stairs for cars, blocks as gates | a marble quarry, derrick | asphalt, dirt, concrete, grass |
| 3 | Water Garden | water as the border of every line | pools and gardens at a bay, needle on three legs | asphalt, water, grass |
| 4 | Promenade | the city's square is the track, buildings carry the way | sea front, spires | asphalt, tiles, plastic |
| 5 | White Hollow | ice and snow that have space and slope to slide in | winter bowl under peaks | snow, ice, asphalt |
| 6 | Cascade | a dam and its basins, one drives down with the water | falls 30 m high | asphalt, grass, water, magnet |
| 7 | Long Shadow | full speed in the crater, right through the shadow of a sundial | the hand of the sundial | dirt, grass, asphalt |
| 8 | Stepping Stones | flights from plate to plate in a lake; each landing decides the next flight | organ of basalt, 62 m | grass, asphalt, dirt, plastic |
| 9 | Grand Tour | once through a country that is a single mountain | peak with cable car | all seven |
| 10 | Crest Royal | one building, visited four times: up its inner wall, over its roof, round its outer wall on a magnet belt, through its gates and over a loop onto its plate | palace gardens by night, the Crown: eight glowing ribs that hold a plate 65 m high, goal and landmark from the first second | asphalt, grass, dirt, wet stone, plastic, magnet |

## What building them taught

**Land**

- A road round the outside of a hill hangs outward if it takes its tilt from the land: `Follow(0)` and `Lean(7)` or more. On a meadow shaped like a
  bowl the bank comes by itself: `h += 25 * a * a * side` with a = (d - 60) / 70 carries 270 to 320 km/h on grass.
- The order of `Level` matters, the slope ring of a later one pulls its neighbours. Earth first, halls and valleys cut to their floor next, then
  slopes, decks and blocks, ponds last. Ponds draw the land around them down to their rim (`around`): keep 16 m from roads that climb.
- Within 14 to 44 m of the stadium's wall the land is drawn to the wall's foot. Keep pools and bowls further inside or lift the foot (`Lift`).
- A painted area hides the ones painted before it, water too: paint, then dig the pond.
- Slabs whose top lies 0.4 to 0.8 m above their surroundings are walls. Pavement in the shallows is land raised by some centimetres and painted.
- From a road that follows the land straight onto another sheet the difference in height fades over 14 times its size. Let the land meet the
  sheet at its edge instead.
- Hints belong to `Way.Tip`, a `Do` in the middle of a course cuts the road and changes its shape a little.
- The floor of a valley must change its lean slowly: `Vale.Calm(64)` for 330 km/h.
- Roads stay 45 m away from the stadium's wall. In Grand Tour's bowl: (|x| / 457)³ + (|z| / 322)³ at most 1.
- Where a built ribbon meets the land, compare both heights with `lab cut`: a dip of 15° at 240 km/h cost 47 km/h, a rise of 3 to 6 m within
  40 m throws the car.
- A road ends exactly at the edge of a roof: `.To(x, z, 0.2).End(yaw)`. From a block with an irregular edge onto the land use `Trace` for 40 m first.
- On open land give the guide nearly the full drivable width (40 to 44 m), narrow it well before a narrow place (30, then 12), and lead it round
  obstacles. The first, simple line only knows the guide.
- `lab legs TRACK plain` drives every section alone, from the speed of a restart and at full speed. Four seconds that find what a line search of
  ten minutes would only fail at.
- Posts of wide gates are obstacles, too: `Wide(left, right)` puts them at the edge of the space, but still on the deck.

**Speed**

- Crests of `Hill` and `Ridge`: slope at most 1.9 h / L, curvature 5.8 h / L². Compare with v² / g: 261 m at 290 km/h, 339 m at 330, 470 m at 390.
  Magnet road holds over a crest up to v = sqrt(70 R): 220 km/h at 53 m, 250 at 69 m.
- Radii at full lock: asphalt 47 m at 200 km/h, 67 at 250, 90 at 300, 114 at 350, 138 at 400; dirt 51, 74, 104, 139, 178; dirt at half lock, where the
  car still gains, 74, 96, 127, 160, 200; snow about 80 m at 190 and 135 at 250; plastic 124 at 300 and 200 at 380; ice 150 at 200 and 280 at 320.
- Climbing h metres costs v² = 50 h (in m/s). 130 m of shallow water bring a car from 260 to 117 km/h: pools in the line stay under 30 m.
- Size grows with speed. Laps at 380 to 430 km/h on loose ground need 190 to 205 m and 20° of bank, and no stones in the loaded part.
- Boost pads outside a bend cost more than they give; a strong pad right before a bend at the limit only causes braking.

**Flights**

- Jumping upwards gains hardly any height: the landing lies at the lip's height or below. Design the landing for the fastest cars and let every
  speed meet it at the same small angle (`Soft`, `Ground.Fall`). At 400 km/h: lip at 6° at most, no rise behind it, landing 140 to 170 m further on.
- Behind a tilted lip the ground keeps the same sideways tilt for some 50 m, or lies lower.
- A leap that works from 200 to 285 km/h over a 14 m stream: `Free().Slope(4, 160).Straight(3).Leap(280, 200)`.
- A gap of 24 m at 200 km/h needs a landing side 1.7 m lower and a lip that rises 4°. A bank lasts until the lip, and both sides share it.
- A checkpoint stands 160 m or more before a gap that wants over 200 km/h, or says so with `Launch`.

**Magnet belts**

- The belt holds a car as long as v² / R stays below 62 m/s² plus the downforce, R counted in the direction of the up vector from pitch and heading together: 220 km/h at
  53 m, 245 at 66 m, 283 at 100 m. Twist adds curvature for the lanes beside the middle.
- So a belt is one free ribbon, `Road.Ribbon`, with heading, pitch and roll fitted together and the curvature checked on three lanes. The one of Crest
  Royal holds from 162 to 275 km/h. Built from separate segments it threw every car off.
- Its upper edge stays below the edge of the roof from which cars arrive.

**Valleys**

- In a valley whose floor leans from side to side the straight line through is a row of humps. At 240 km/h: bends of 95 m, lean 18 times the
  curvature. With 26 and shorter bends the cars flew three times and lost 20 % each.

**Lines**

- Two ways are worth it when they lie within 0.3 s and one of them asks for more. Walls and houses across the way: 76 to 90 m apart, centre 10 m off
  the middle, at 280 to 320 km/h.
- Slalom between planters at 280 to 320 km/h: radius 5, centre 10 m off the middle, 76 to 90 m apart.
- A search from nothing ends 1 to 3 s above a line that has matured over several runs: `lab best 40 3 TRACK` afterwards.
- Holes in the floor count as obstacles for the line search, so it tries both sides.
- Fast laps of constant radius give the robot a still wheel (25 to 34 %), and flights count as still, too. Accepted on Long Shadow and Stepping Stones.
- Checkpoints right behind a landing or the exit of a bend; 200 m of run-up from a checkpoint to a leap that needs 255 km/h. Behind the finish 60 m of flat
  ground, 110 m at 340 km/h, 150 m at 400.

**Night**

- All lanterns are baked into one picture of the ground from above (`GlowMap`, 512 x 512). Any number of them costs one texture look-up, and the car
  drives through their light. A lamp gives its colour as brightness on the ground below it, about 0.5 to 2.6, and its reach in metres.
- Lamps in the ground along both edges (`Studs`) show the way better than high lanterns; both together make bends readable at 250 km/h.
- Walls with a pattern run round a building without a break (`Border.Along`); the bays are stretched so that whole windows fit between corners.
