# Update 2: plan and progress

Working memory of the second major update. The request stands word for word at the top of `Requirements.md`; the research behind it, its
principles and the rules S1 to S14 are in `Summer2026.md`. Tick things off here, newest findings at the end.

## Audit of the fourteen existing tracks, as they were before the update (measured with `lab measure`)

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
  (`lab bench tm`), retuned, described in `Driving.md`. An optional pedal for lifting stays an idea.
- [x] **Ground**: a sculpted, drivable height field per track (hills, terraces, basins, banks), smooth for the wheels, with painted grounds whose
  edges are exact for eye and tyre (`Core/Land`: `Ground`, `Area`, `Vale`, `Road.Land`).
- [x] **Decks**: squares, roofs, terraces and ramps of any outline (`Block`, `Deck`, `Ramp`).
- [x] **Guides**: routes over open ground without a lane (`Trace`); race rules, line search and simulated drivers understand them.
- [x] **Architecture**: venues designed as one composition (`Stadium`, `Venue`, `Scenery.Works`, `.Halls`, `.Basalt`, `.Alpine`), a landmark each.
- [x] **New tracks**: series "Open Grounds", see below. Ten tracks.
- [x] **Corrections** of the fourteen existing tracks after the table above, see "The fourteen older tracks, set into land".
- [x] **Settled land**: ground that grows round finished roads (`Settle`), and open country that a theme's own landscape continues (`Country`, `Port`, `City`).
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

## The fourteen older tracks, set into land

Every one of them kept its idea and its best places, and lost its stilts, most of its fences and its plain bends.

| Track | What it was | What it is now |
| --- | --- | --- |
| Kickoff | ribbons on stilts | down a hill of the stadium, over its plateau and into the valley; banks of earth instead of fences, the wall ride is an earth wall |
| Clay Court | a clay road between rails | a field of clay from stand to stand: banks, moguls, rollers and a pit; whoever runs wide is still on clay |
| Patchwork | decks with pieces missing | paved terraces with basins in them, laid across a quilt of lawn, clay and plastic that is open to drive on |
| Wallflower | walls in the air | a flood channel sunk into a park, water where its floor should be; a magnet ribbon turns over above the lake |
| Cold Shoulder | a bob run on stilts | a winter sports ground 88 m high; the bob run is dug into the snow between two hills |
| Undertow | pipes and basins in the air | a park by the bay: water runs down from lake to lake and its arms reach across the road |
| Needlework | narrow ribbons | a rolling landscape of hedges with giant sewing things as gates and marks; the finish lies in the eye of the needle |
| Zenith | towers of loops | loops that stand on the land; the great one on a plateau in the middle, in sight from everywhere |
| First Light | a coast road between rails | the coast itself, from a headland 100 m high down past terraces, bay and village to the surf |
| Red Ribbon | a canyon road | off a table mountain, over the canyon and back through it; the dry river is as wide as the canyon |
| Neon Tide | lanes in a harbour | one port: a dry terminal, whose roof the lap ends on, a yard, a wet dock with a magnet wall, barges; a low road and a high road of the same worth |
| Whiteout | a road through snow | the mountain from the summit to the ski stadium: open slopes with islands of rock and fir, a frozen lake, a bob run through the wood |
| Skyhook | ribbons in the sky | the tops of a ring of mountains above a sea of clouds, a dam with its lake, high pastures, a ridge |
| Crown | neon ribbons over a city | the city: roofs, a building pit, a glass front 40 m high, a station, a fountain square, then engine off over three roofs into a dry canal whose banks turn the car for nothing |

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

**Roads first, land afterwards** (`Settle`, `Country`)

- `b.Settle(halfX, halfZ, …)` lets the ground of a stadium grow round roads that already stand; `b.Country(near, far, …)` does the same with the open landscape
  of a theme. Every road node is *Land*, *Low* (a slab just above the ground) or *Bridge*. A road that crosses above another one, or one marked
  `Carried()`, stays a bridge. That turned fourteen tracks on stilts into tracks on ground without losing a bend.
- `b.Open` shapes the country: `Sea`, `Drop`, `Shelf`, `Ragged`, `Clouds`, `Canyon`, `Chasm`, `Cut`, `Butte`. `Cut(road, from, to, beside, edge)` digs a channel whose floor
  follows the lean of the lane: this makes a canal with banks out of a banked road.
- Land under a flight is kept clear only until the path meets the real road. Before that rule, trenches and lumps appeared beside landings that level out.
- Land settles beside a lane that leans up to 37°. Steeper things are walls with their own body.
- Whether a course takes its heights from `.Y` or from the land is decided where the course begins. Every course ends with `.End()`.
- `Wave(a, at, half)` repeats every 360: made for angles. For distances use `Crest(s, at, half)`.
- `Pivot(1)`, the default, keeps the inner edge of a banked road at the planned height; `Pivot(0)` turns it about its middle.
- `Turn(…, pitch)` eases the slope over the whole bend. When height matters: `Slope(0, 170)` first, then the bend.
- The first crest of a track must not be a ramp. On Meadow Line a climb of 21° in 45 m threw everybody who did not brake 20 m into the air. The same
  height on 150 m, never steeper than 10°, gave a faster and calmer track.
- A road round the flank of a hill needs a shelf outside of it, or a wide line ends in the valley: ground at the road's height for 15 m, then a rim that
  rises 7 m on 35 m. The rounded maximum of two shapes, (a + b + sqrt((a - b)² + k²)) / 2, joins such a shelf to a hill without a kink.
- Painted water counts only below its own level (`Paint.Level`): a road or a hump that rises out of a pool is dry.
- A house or a wall must not stand on the width of a road that crosses its square (`lab seams` lists it): the robot learns the way round, people do not.
- A checkpoint on open land behind a leap needs ± 38 m, otherwise people pass beside it and drive on for nothing.
- A name for two different building blocks is a trap: `Pipes` meant basalt columns and, with whole numbers, a stack of concrete tubes 322 m long.
  `lab near TRACK at x y z radius` shows what stands in the way.

- Ground behind a lip must lie below the path of the slowest car that is meant to make the leap, from the very edge on. On Kickoff a meadow stood
  40 cm higher than the lip: slow cars were thrown ten metres up. `lab lips` flies every gap and finds such places.
- Rings and masts over a leap stand outside the road plus the drift of a car in flight. Scattered trees keep 4 m from every lane (`Grove` checks it);
  whatever `lab report` calls an INTRUDER must be meant to be there.
- A road that lies on a square must leave it across a straight edge. On a rounded corner it hung 30 cm above the lawn for 14 m, and the car was
  thrown up where its own deck began. Squares get a tongue as wide as the lane plus 3 m a side (`Area.Plus(Area.Box(...))`); `lab seams` finds such steps.
- Between a checkpoint and the next leap lie at least 50 m of straight road, and `Launch` gives a respawned car some 30 km/h more than the leap needs.
  With 24 m, whoever steered at all after a respawn landed 20 m beside the ship, again and again.
- Beside a landing nothing stands for the first 100 m: a crooked landing costs speed, it must not end behind a container.
- Where a road forks, the wall of the one starts only behind the fork (`Road.Late`), so that both ways can be seen from afar.

**Leaning and rolling**

- A wall is worth building only where the floor cannot hold the speed: `lab ride TRACK DIST wall` compares both.
- A window in a wall sinks the car by 1.4 m at 385 km/h if it is 17 to 19 m long: one steers round it. Windows stand at least 70 m apart at 310 km/h.
- A half roll at 350 to 380 km/h needs 150 m and a lane of 14 m; at 290 km/h 120 to 130 m. No booster right before it. `Barrel(254, 7, 1)` holds up to 460 km/h.
- A twist of 180° needs length: distance from the middle times change of the twist rate stays below the 62 m/s² of the magnets. 84 m hold from 230 to
  300 km/h, 52 m were too short. A roll that starts upside down turns about the middle of the road (`Pivot(0)`), otherwise the road bends away from
  the car faster than any magnet holds above 395 km/h.
- A loop with missing floor: to change sides upside down at 430 km/h people need 120° of the loop between the two holes, and both holes leave a strip of
  0.9 m beyond the middle. With 100° and 0.6 m every third fast driver fell out.
- A wall in the line of a car at 400 km/h gets a glass rim: the fastest line always runs close to the upper edge, and people who follow it need the rim.
- A skylight or hole on the inside of a bend stays short enough to be passed on either side.
- Waves of turf that lean from side to side want 140 m per wave above 240 km/h.
- From crest to crest at 300 km/h: hills of 1.5 m every 56 m, the car touches each of them only at its top.
- Steps of a stair at 420 to 460 km/h: 3 m on 58 m, at 330 km/h 1.7 m on 38 m.

**What forty trembling hands found** (`lab grade`, fastest line, last round before version 0.3)

- Most losses on open ground were not crashes but checkpoints driven past: openings of 36 to 48 m were too narrow there. Now 60 m wherever the ground
  allows it, 76 m behind leaps and slides (`lab gates` lists what is free beside every gate). Wider gates also gave lines that were a second faster.
- A slope that carries a car in a bend must be higher than the fastest crooked car climbs: 5.2 m along the slope let half of them slide out over its top at
  230 km/h with 20° of drift, 7.6 m hold them. On the first track of a series a rim of glass stands on top.
- Walls of an ice channel begin 40 m before the ice, on asphalt. When they grew where the ice began, cars hit them where they were one metre high.
- The way onto a belt that floats needs a mouth twice as wide as the belt: 28 m, narrowing to 14.
- Where a loop comes down again, its underside is a trap: a car that misses the entrance at 330 km/h drives under the exit and is wedged there. The rails
  of the entrance therefore begin 50 m before the loop, 28 m apart.

**Gates on open land** (what sixteen beginners, sixteen average and sixteen good drivers found in the last round)

- A gate is as wide as the ground on which a car can come along, not as wide as the road: 24 to 38 m to each side. Arches as narrow as the road stood on
  open land in twenty places; whoever landed or slid beside one drove on for nothing until the car was called lost 90 m further on.
- A car that passes an open gate up to 8 m beside a post still gets it (`RaceSim.Give`), but only if it is the gate that is due.
- A wide gate at the exit of a loop also reaches across its entrance and counted before the loop was driven. It stands 20 to 30 m behind the loop.
  The same happens where a road comes back beside itself: `lab gates` names every gate that counts too early.
- Posts stand on the land, not in a lane of another part of the way, and 7 m or more from the fastest line.
- A leap that slow cars must make is short enough for the slowest: Neon Tide's last jump asked for 205 km/h and got 180 from beginners. A booster in front
  of it made things worse, because it turned small mistakes into large ones; a shorter gap helped at once.
- A pool lies on level ground. On a slope of 4° its water covers only the lower end, and a road that dips below the sea shows the sea instead.

**Where the last cars were lost** (the round before version 0.3, driven on the finished land)

- A wall must not begin like the eye of a needle. Where it began right beside the road, a car that came along 10 m further out got behind it, was thrown
  over it and lost: 15 of 40 runs on Clay Court. A wider mouth alone made it worse, because the fastest line moved out with it. What works is a bank that
  starts low 160 m before the bend, where nobody is near it, and grows into the wall (`Edges(low, wall).Deploy(0, 0.16)`).
- Beside every difficult stretch of road the land must be more difficult still. The fastest line went round the humps of Clay Court over smooth clay, and
  cut across a bend through a little wood. Now lawns lie beside the humps, and the inside of that bend is a hill that leans the wrong way.
- A bank of 40° is a ramp for a car that arrives at 350 km/h, and even at 200 km/h when it comes in crooked. Where a fast stretch ends in a bend, the outside is a
  round wall of 62 to 76° with glass on top.
- The foot of a ramp over a gap is as wide as the cars arrive, 38 m behind three waves, not as wide as the road: a third of all losses on Red Ribbon were
  cars that drove past a ramp of 20 m into the canyon.
- An obstacle behind a landing stands on the outside of the bend, never at its inside: whoever lands fast drifts towards the outside, and everybody
  steers for the inside.
- No trees, stones or gaps in the ground where cars slide out of a bend, least of all on ice. Eight metres of missing deck beside a road of sixteen stop a
  car dead, so a bridge is as wide as the slides on it.
- Behind the last bend the bank of the stadium itself rises 18 m. A free-standing rim of snow in the same place was flown over, however high it was.
- What scenery puts into the way must be known to the line planner, too (`b.Obstacles.Add`), or the simulated people aim at it.
- A respawn gives back the speed of the gate only to a car that passed it straight. Handed back in the middle of a slide it left the road a second time.

**Ice channels**

- Floor 2.6 m, walls with a radius of 6 to 13 m, 70 to 88° high, glass on the rim, bends of 85 to 110 m eased over 100 m, bank 0 to 44°: the channel carries
  a car from 180 to 280 km/h even when nobody steers. Mastery is not to touch the ice more than needed.

**Silence** (engine off)

- Without an engine the car loses about 12 % of its speed per kilometre, plus what the tyres scrub off in bends. Bends need 1.6 to 2 times the radius
  of full lock: near full lock one bend of 46° cost 55 km/h, 66° on 131 m cost 5 % at 238 km/h.
- Give the car height to spend and the way becomes a question of lines. A bank holds the car in the bend for nothing, a flat bend costs speed.
- A respawn keeps the engine off and hands out only the speed that the next leap needs. Before that, going back to a checkpoint was the faster way.
- A car that stands still in a silent section is taken back after half a second instead of being lost.

**Night**

- All lanterns are baked into one picture of the ground from above (`GlowMap`, 512 x 512). Any number of them costs one texture look-up, and the car
  drives through their light. A lamp gives its colour as brightness on the ground below it, about 0.5 to 2.6, and its reach in metres.
- Lamps in the ground along both edges (`Studs`) show the way better than high lanterns; both together make bends readable at 250 km/h.
- Walls with a pattern run round a building without a break (`Border.Along`); the bays are stretched so that whole windows fit between corners.
