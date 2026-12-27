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

- [ ] **Physics benchmark**: acceleration, turning and slowing of the campaign's cars per ground, taken from the replays; compare with ours; retune.
- [ ] **Ground**: a sculpted, drivable height field per track (hills, terraces, basins, banks), smooth for the wheels, with painted grounds whose edges are exact for eye and tyre.
- [ ] **Decks**: squares, roofs, terraces and ramps of any outline, open at the edge or not.
- [ ] **Guides**: routes over open ground without a lane; race rules, line search and simulated drivers understand them.
- [ ] **Architecture**: venues designed as one composition, with a landmark each.
- [ ] **New tracks**, most of them in stadiums. Each with a sheet: idea, place, chapters, what every section inherits and hands on, two-line places.
- [ ] **Corrections** of the fourteen existing tracks after the table above.
- [ ] **Validation**: `measure`, `grade`, `crowd`, `crash`, drawing cost, phone player; medals, ghosts, documents; version 0.3 to the owner.
