# Study of modern Trackmania's track engineering

Why this file exists: the first major update asks for tracks and physics measured against
modern Trackmania, above all its 2026 campaigns, and for proven principles to come before
personal taste. This is what the study found, with the source of every number, followed by the
rules our own tracks have to obey and how each rule is checked. Nothing here is copied into
the game: no layout, no name, no block, no picture. We take principles and build our own tracks.

## 1. What was studied

| Material | What it gave |
| --- | --- |
| Official seasons Winter, Spring, Summer, Fall 2026 (100 tracks): official articles, author times and records of all 100 tracks, three to nine frames each from drives of 96 of them | lengths, speeds, surfaces, cross-sections, obstacles, settings |
| Nadeo's guidelines for the signature obstacles of the 2027 Black Tracks ([article 9288](https://www.trackmania.com/news/9288)) | the official definition of a good challenge |
| Update articles for 2026 and 2027 ([8948](https://www.trackmania.com/news/8948), [9385](https://www.trackmania.com/news/9385), [9286](https://www.trackmania.com/news/9286)) | direction of the game today |
| Trackmania Wiki ([Physics](https://www.trackmania.wiki/wiki/Physics), Surfaces, Gears, Drift, Speedslide, Wallbang, Wallride, Bobsleigh, Icy tires, Wet wheels, Mapping, Speedcheck and others) | measured physics, techniques, what mappers criticise |
| Community wiki, [guide to fullspeed mapping](https://wiki.trackmania.io/en/content-creation/map-editor/fullspeed-mapping-tips-and-tricks) and guide to scenery | rules for loops, wall rides, turnovers, corkscrews, readability |

Video pages ask automated readers to sign in, so whole videos were not watched; the frames are
the preview pictures that search results show to everybody.

## 2. Numbers

**Length and depth.** Author time is Nadeo's own very good run; the record is the best human run.

| Colour (20 tracks each) | Author time, median (range) | Record, median | Author ÷ record |
| --- | --- | --- | --- |
| White | 25.5 s (22–31) | 21.5 s | 1.18 |
| Green | 29.5 s (23–46) | 26.6 s | 1.15 |
| Blue | 35.1 s (28–96, the long ones are laps) | 31.1 s | 1.11 |
| Red | 50.8 s (41–125, laps again) | 44.7 s | 1.09 |
| Black | 75.7 s (62–96) | 67.6 s | 1.08 |

Tracks are short and dense. Even on the easiest ones the best drivers find another 18 %.
That gap is what "easy to learn, hard to master" looks like in numbers.

**Speeds seen on the cars' displays:** technical road 150–300 km/h, dirt 150–250, ice and
snow 100–260, water 150–390, grass 180–290, full speed 400–860.

**Car (exactly known for the Stadium car of the older games, same family):** steps of 10 ms;
engine 16 m/s² to 100 km/h, 11 to 200, 7 to 400, 5.5 above; steering from centre to full lock in
0.05 s; 100–0 km/h in 12.8 m; coasting costs 1 m/s² plus 30 % of the speed per second; sideways
grip falls by a third between 100 and 500 km/h; gravity about three times Earth's; dirt has 90 %
of the drive, 40 % of the braking and 25 % of the side grip, grass 40 / 5 / 15 %. Sliding at a
small angle replaces the falling engine force by a constant 10 m/s²: that is the speedslide.

**Collisions:** the game "does not bounce it back like a ball. It removes part of the speed going
into the surface and pushes the car back out"; friction along the wall is capped, so a glancing
hit at 290 km/h kept 93.6 % of the speed. The modern game adds an acceleration penalty for a
moment after a wall hit, so that walls are never the faster way.

**Medals by default:** gold 106 %, silver 120 %, bronze 150 % of the author time.

## 3. How the tracks are built

What the frames of 96 tracks have in common:

1. **The cross-section does the work.** Hardly any road is a flat strip between rails. Nearly all
   have sloped, coloured shoulders on both sides that climb 20–45° to the border. Outside, the
   slope is a bank that carries more speed for those who trust it; inside, it is a cut that upsets
   the car. Others are troughs, quarter pipes, tilted slabs, or wide platforms with open edges.
2. **Platforms.** Wide slabs without borders, 1–3 road widths across, tilted, with holes, corners
   missing and the next slab one level lower. The line is chosen, not given.
3. **Two to four surfaces per track,** changed where it matters: at the start of a braking zone, in
   the middle of a bend, at a landing. Dirt and road, grass and plastic, snow and road, water and
   road, ice trough into road. Penalty ground (snow, sand, meadow) lies on the shortcut.
4. **Surfaces echo.** Tyres stay icy or wet for a while; the first bend after the ice is part of the ice.
5. **Static obstacles on the line:** pillars at the exit of a bend, cubes with arrows in the middle of
   the road, holes in a platform, deflector walls, narrow gates, bridges barely wider than the car.
6. **Vertical design.** Crests right before bends (the car is light when it needs grip), dips that
   press it down, ramps with short flights of 0.5–1.5 s, landings on slopes, drops to a lower
   level, roads that cross above and below themselves on pylons.
7. **Speed is made, then tested.** Boosters stand before loops, wall rides, quarter-pipe turns and
   uphill jumps; engine-off zones make the player live on momentum.
8. **Rhythm.** A signature section, alternating with faster passages in which the speed won or
   lost is felt. Track identities last 5–15 s; the harder, the shorter.
9. **Readability.** Chevron signs stand along the outside of bends, big screens with arrows hang
   over jumps, borders have one strong colour per track, checkpoints are arches or rings that
   can be seen from afar. The next section is visible before it begins.
10. **Settings.** The stadium is a park inside an arena: terraces, trees, ponds, towers, stands, roofs
    and screens around and between stacked roads. Other places use one landscape each.

## 4. What makes a challenge good (official criteria, condensed)

* 5–15 s on a clean run; difficulty scales inversely with length.
* A visible time gain between a safe run and an optimal one, through execution and not luck.
* No randomness: no unreliable bounces, uncertain wall contacts or landings that differ on equal input.
* Fair for keys and for analog steering. Fair restart from the checkpoint, never a standing start
  into something that needs speed. No cuts; block them visibly.
* Readable at once, also for someone who has never driven it; no hidden car, no blind turns.
* An easier version can stand elsewhere on the track.

Mappers add: there must always be something to do; prefer soft speed checks (a second landing for
slow cars) to holes; avoid long flights, tight speed checks followed by a bend, forced low-speed
slides, uncalculated gear changes; smooth transitions, all four wheels landing together; loops
without steering; wall rides whose size matches the speed, entered and left at a shallow angle
through a long quarter pipe; after a turnover 100–130 m to settle; keep a buffer between road and
scenery, never inside a bend; let walls and platforms point the way.

## 5. Rules for our tracks

| # | Rule | How it is checked |
| --- | --- | --- |
| R1 | One **signature** of 5–15 s per track, introduced earlier in an easier form | track sheet in `Docs/Tracks.md` |
| R2 | **No idle road.** Flat, straight, single-surface road without a task is at most 15 % of the length, never longer than 2 s | `lab grade` |
| R3 | At least **three surfaces** with different handling on every track after the first, changed where they matter | `lab grade` |
| R4 | At least **six kinds of components** per track (banks, crests, uneven road, obstacles, jumps, wall rides, loops, platforms, troughs, patches of other ground …) and none on more than 40 % of the length | `lab grade` |
| R5 | **Three-dimensional.** In the stadium roads cross above or below at least four times and span 25 m of height or more (first track: two and 14 m) | `lab grade` |
| R6 | **Depth.** A careful run (early braking, no slides, the best of 15 combinations of pace and line) or a run with unsteady hands costs at least 10 % against the best line; the careful one never more than 36 %, or the track is a wall for beginners | `lab grade` |
| R7 | **Consistency.** Of forty runs on the best line with unsteady hands at least 80 % (easiest tracks) to 40 % (hardest) finish without a single fall | `lab grade` |
| R8 | **Flights are short:** up to 1.8 s, impact below 17 m/s, landings long enough for ±12 % speed | `lab grade`, `lab report` |
| R9 | **Every checkpoint is drivable** after a restart from it, with its launch speed | `lab check` |
| R10 | **No cuts** that skip a section | search driver, `lab check` |
| R11 | **Everything is static** | no moving obstacle type exists any more |
| R12 | **Readable:** next section visible 1.5 s ahead, chevrons outside bends, one colour per track | pictures from the drive |

## 6. Benchmarks for the car

| Topic | Trackmania | Our target |
| --- | --- | --- |
| 0–100 km/h | 1.7 s | 1.5–1.7 s |
| Coasting | 1 m/s² + 30 %/s | clearly felt: lifting is a tool of its own |
| Steering to full lock | 0.05 s | 0.08–0.10 s (thumb on glass) |
| Glancing wall hit | keeps 90 % and more | 10° at 300 km/h keeps ≥ 88 %, then a short loss of drive |
| Frontal hit | speed is absorbed, small rebound | straight back at 6–12 % of the impact speed, no yaw |
| Air | brake stops the nose from dropping; steering keeps or stops the turn | the same two tools |
| Tyres | icy and wet tyres echo on the next surface | the same |
| Speedslide | pays above 400 km/h on road, 200 on dirt, grass, plastic | the same idea, own numbers |

## 7. What building the tracks taught us

Found by grading and regrading; every number comes from a run that failed first. Distances in metres, speeds in km/h.

**Bends and walls**
* Above about 250 a trembling hand leaves a bend with 25 to 34 m/s sideways. Such bends need a tall wall; slopes and berms of 26
  to 40° belong to bends below 220.
* A right turn throws the car to the left: wall on the left. The line out of a fast section ends on the *outer* side of the
  next wall bend, so nothing may stand there.
* A slope only pays when the bend is too tight for the approach speed. Clay or snow on the inside of a banked bend sends
  drivers onto the slope by themselves.
* Neighbouring walls need the same profile, and walls are folded down over a few metres, never cut off.
* Every track needs one section without any wall, or the careful driver is hardly slower than the fast one.
* Steep banks (40° and more) turn about the middle of the road, gentle ones about the inner edge.
* Bends that reverse in a clay trough pump a car up the slopes: keep them slow, put a straight between, or turn one way only.

**Holes, blocks and edges**
* Holes for a slalom overlap by five metres and follow each other every 66 m at 200 to 280.
* Around a hole on the inside of a bend stands a low wall with a corner, if a jump follows. Otherwise it swallows whoever cuts early.
* A block close to a fence has to touch it. Blocks come 75 m or more behind a landing.
* Two teeth of a comb leave at least 1.6 m on each side of the free lane, or the fastest line has no room to breathe.
* Boulders and pillars belong on the short way, pipes and posts where a wide exit would lead.
* Pools and patches need glass on both sides. A painted slope is a dry way round.

**Uneven ground**
* Rollers and moguls want flat edges with glass, 34 m to settle behind them, and 45 m between a drift and the first wave.
* Between moguls the road is free: that straight line is the reward. A smooth strip beside rollers is three metres wide.
* Direction changes on a crest of radius 150 turn an idle bridge into a task.
* Humps on half the width run out under the fence, or cars catch their edge. Towards the free lane a hump of 1.2 m needs a flank
  of 3 m: at 330 a steeper one lifts one side of the car and rolls it over.

**Jumps**
* The runway is 45 m long, straight and between glass. Landings are 20 to 24 m wide, fall away at 5 to 11° (8° above 480) and
  are longer than the longest flight. The finish line stands behind the point where the fastest car comes down.
* To shorten a flight, lower the ramp, not the target time. A booster right before the lip makes flights of two seconds.
* A gentle last jump: 3° ramp, half a second of flight, 82 m or more to the line.

**Water, ice, magnets, silence**
* A pool costs a slow car three times what it costs a fast one. It may follow a wall ride only after the car sits on the wall.
* Tyres stay wet or icy for two seconds: the bend that comes then is part of the pool.
* An upside-down magnet road is entered and left by a roll of 110 m about the middle of the road.
* Without the engine a drop of 65 m keeps about 250 over a kilometre. A slope of two degrees is enough.

**Speed levels**
* Above 400 nearly every metre has to be a bend: S-curves of radius 300 to 430. A held slide is worth it at radius 160 for 390,
  200 for 420, 240 for 450, 300 for 480.
* A crest needs radius 50 at 145, 120 at 250, 190 at 360 for the wheels to stay down.
* Loops: 48 m high from 215, 70 m from 235, and 30 m of sideways shift, or the way out meets the way in.

**Fairness**
* The driving surface never lies below the underside of anything else within reach: cars that fall must not be trapped.
* Two outdoor roads keep 50 m between them in plan, or the ground between them becomes a wall.
* A gate that cuts the engine stands 14 to 18 m behind a checkpoint and spans the whole road, slopes included.
* A jump on a section without an engine has to work at the speed of the slowest arrival, not only at the speed of the restart.
* On a wall every metre up costs twice: against the weight and against the bend. Windows that alternate low and high leave 8 m
  free, and the last one, where the wall already folds down, asks for less than the others.
* Where the floor is missing, a ledge of 1.4 m stays at the foot of the wall. Without it the car falls before it has climbed.
* Holes in a ceiling lie 38 m apart at 240. A loop and a roll after it need 90 m between them, or half the drivers enter the
  roll while they are still straightening up.
* A lane beside a pillar is 4.2 m wide where the engine is off: one metre on each side of the car.
* Teeth on a road without a fence leave 11 m of 18 free. The hands need room on both sides of the line.
