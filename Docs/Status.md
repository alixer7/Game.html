# Status

Read this first when picking the project up again. Update it with every larger change.

## Objective

A 3D arcade racing game for phones, made with Unity, in the spirit of modern Trackmania but with its own tracks, assets and
look. In this order: track design and engineering, driving physics, modern graphics. Then precise touch controls, time-trial
play that makes one want to restart, and a stable 60 frames per second on a Snapdragon 8 Gen 3 with settings for weaker phones.
It is not finished because it runs. It is finished when it feels and looks like a professional game.

## Second major update (open grounds, architecture, physics): version 0.3

The request stands word for word at the top of `Requirements.md`. The study of all 25 tracks of the Summer 2026 campaign, the comparison, its
principles and the rules S1 to S14 are in `Summer2026.md`, the plan and everything that building taught in `Update2.md`, the tracks in `Tracks.md`.

| Part of the request | State |
|---|---|
| Study of the 25 campaign tracks, one by one, then compared and turned into rules | done: `Summer2026.md`; figures come from the 25 track files, the designers' own runs and a hundred public replays (record and places 100, 1,000 and 9,900 of every track) |
| The place is part of the track: drivable land, squares, roofs, lakes; roads set into hills instead of on stilts; fences only where they serve | done: `Core/Land`, `Venue`, `Scenery.Works`, `.Halls`, `.Basalt`, `.Alpine` |
| New tracks from the study, most in designed stadiums | done: ten tracks, series "Open Grounds" |
| Audit and correction of the fourteen older tracks | done: audit table in `Update2.md`; all fourteen were set into land and rebuilt where they were weak |
| Physics after modern Trackmania: grip, turning, slides, weight, landing, wet and icy tyres | done: compared with the replays by `lab bench tm`; `Driving.md` |
| Collisions: heavier, straight back after a head-on hit, no needless spin | checked again with several thousand impacts (`lab crash`), but the response to walls is still the one of 0.2; the owner has to say whether it feels heavy enough |
| Obstacles stand still | done: nothing on any track moves |
| Tested with simulated people, unsteady hands, random taps, drawing cost | done, see below |
| Records of older versions are dropped, settings kept (`Profile.Edition` 3) | done |
| Baked light | shaders are ready for it, the baker is still missing |

## Earlier versions

- **0.1**, December 2026: six tracks, the whole frame of the game (time trial, checkpoints, ghosts, medals, menus, touch, sound, Unity project).
  The owner liked graphics and performance, and asked for deeper tracks and physics.
- **0.2**, 27 December 2026: stadium "Crest Arena" with eight tracks, six old ones rebuilt, new physics and collisions, tips, tyre states. The owner
  praised graphics, speed, surfaces and foundation, and found the tracks closer to Trackmania Turbo than to modern Trackmania: roads on
  stilts between fences, with the place as mere scenery. That became the second update.

## Verified so far

<!-- verified: figures of version 0.3 -->
- **Every track can be driven:** all 25 stored lines (Neon Tide has two routes) reach the finish on the final geometry, and so do the four medal ghosts and the
  apex run of each track. The ghosts' times were matched to the medal times; the largest correction of a run is 4.5 %.
- **People get home:** 1,152 runs by simulated people (48 per track, a third of them beginners) all reached the finish, with 0.16 returns to a checkpoint per run on
  average and 0.8 in the worst group (good drivers on Zenith). Figures per track in `Tracks.md`.
- **Collisions:** `lab crash` meets every requirement: 3,600 runs into borders, none left the road; 567 landings on top of borders, none got stuck; no needless spin.
- **Same input, same result:** `lab check` passes, with the determinism, storage, input and text checks.
- **Random play:** 202 minutes by two random players (tapping, dragging, leaving, 87 new starts, 202 races on all kinds of tracks) without a problem.
- **Drawing cost** per picture over a whole race, on average (at most): Whiteout 878,000 triangles (1,586,000) in 348 calls (610), Skyhook 843,000 (1,400,000) in 337,
  Red Ribbon 793,000 (1,286,000) in 315, Grand Tour 742,000 (1,096,000) in 348, Zenith 703,000 (1,061,000) in 341; all others are lighter. The heaviest of version 0.2, which ran
  smoothly on the owner's phone, was Zenith with 982,000 (1,413,000) in 425 calls.
- **Loading:** a track is built about three to five times as fast as when its land was new, and what is built is bit for bit the same (checksums of `lab load` for all 24
  tracks). Choosing another track in the middle of a build ends that build at once (`lab load switch`). On the phone's runtime, on this computer, Whiteout went from 10.1 to 4.6 s and Crown from 8.3 to 2.8 s; version 0.2 needed 1.6 and 0.9 s for its smaller
  tracks. A race of Whiteout keeps 151 MB in use instead of 366. On a real phone neither time nor memory has been measured: the start page shows the loading time
  behind the frame rate when *Show frame rate* is on.
- **Emulated Android phone** (Android 11, no real graphics chip, about a hundred times slower than a phone): version 0.3 installs over 0.2, starts, shows menus and races
  Meadow Line and First Light by touch, comes back after leaving with the home button, and survives random taps. Frame rate and loading time cannot be judged there.
- **Processor:** a frame of Whiteout costs 0.2 ms for the game and 0.3 ms for the sound on the phone's runtime on this computer.
- **Shadows:** `lab shade` traces the light from up to 5,000 points of the roads of every track: none lost its shade by the lighter shadow maps.
<!-- end of verified -->
- **Unity layer:** all scripts compile for editor, Android and iOS; every shader variant compiles with the real pipeline
  includes; `lab stage` runs the layer against a stand-in for the engine.
- **Pictures:** no broken pixels while driving through the tracks (`scan`). With imitated 16 bit arithmetic they look the same.

## Not verified yet

These need a Unity editor or a real phone, which the development environment does not have:

- The project has not been opened in a Unity editor yet. Scripts are compiled against Unity's published assemblies for the
  editor, Android and iOS, every shader variant is compiled with the real pipeline includes, and every generated settings file
  is compared with files written by Unity. A first import can still show something these checks cannot see.
- Frame rate, heat and memory on a real Snapdragon 8 Gen 3. Budgets are set from counted draw calls and triangles; the owner
  reported that versions 0.1 and 0.2 run smoothly.
- How the touch controls feel under a real thumb. Sensitivity and response curve are first guesses made by calculation.

## Next

1. Feedback from the trial of version 0.3 (sent on 28 December 2026): openness of the tracks, route finding on open ground, driving, weight of collisions, difficulty,
   frame rate and loading time in the largest places.
2. Baked light: soft shadows and bounced light in every place, computed by the lab and shipped with the game.
3. Polish list below.
4. More to come back for: practice from any checkpoint, daily goals, sharing ghosts, a track editor built on the same vocabulary, an optional
   pedal for lifting the throttle.

## Known issues

- Some rules are missed on purpose or by a little (`lab measure rules`): Quarry Court, Red Ribbon and Whiteout brake for 21 to 26 % of the time, because
  tight terraces, switchbacks and ice are their idea; Meadow Line, Quarry Court and Water Garden, the three easiest, climb a little less than the
  campaign does; Kickoff still has a third of its way in the air.
- The best line is no line for everybody: driven with trembling hands it still ends beside the road quite often on the hard tracks (column *Finish* in
  `Tracks.md`). Simulated people, who choose their own speed, get home everywhere.
- Small things that could look better: stepped hedges, jagged contour lines on small humps, plain stones of the hours on Long Shadow.
- The crowd and the arena's sounds are synthesised and were only checked by measurement, not by ear.
- Untested road parts, not used on any track yet: kicker, wind zone, Immelmann turn.

## Decisions

- **Land is a height field with exact edges.** Every track sculpts its own ground (`Core/Land`): hills, terraces, basins, banks and blocks. Painted
  grounds end exactly where the eye sees them end, because the tyres ask the same outlines the shader draws. Roads are laid on it, cut into it or
  carried by banks of earth; pillars are the exception.
- **A route over open ground needs no lane.** A guide (`Trace`) tells race rules, line search and simulated people where the way leads; the player sees
  land, buildings, gates and lanterns. Leaving the way costs time, not the run: a car counts as lost only far outside or after it stood still.
- **Checkpoints and finishes are as wide as the ground beside the road**, 40 to 76 m where there is open land, and still count for a car up to 8 m
  beside a post. Narrow ones punished cars that were merely off the best line. `lab gates` finds posts in the way and gates that count too early.
- **Going back to a checkpoint gives back the speed it was passed with**, the second time a calmer one that still reaches the next landing.
- **What stops a car that slides out of a bend:** first slope or grass, then a wall that carries it, and only on top of the wall a rim of glass.
- **The core knows no engine.** Physics, tracks, scenery, rules and menus are plain C# in one assembly. They can be tested in
  seconds, run identically everywhere, and Unity only shows the result.
- **Own physics instead of PhysX.** Time trials need the same result for the same input on every device. Fixed 100 Hz steps, own
  trigonometry, no random numbers.
- **Ghosts store positions, not inputs.** Twenty positions a second with smooth interpolation: small files that stay valid when
  the driving model changes.
- **Loading uses all cores.** Ground heights, land meshes, the search tree of the collision, lamp light and the choice of plant positions are independent
  questions and run in parallel (`Rows`); everything that throws dice keeps its order, so the world stays identical bit by bit.
- **What was only needed for building is given back.** Raw meshes and collision lists are released as soon as they are packed. Road samples (`NodeList`) are
  looked at in place: copying their 216 bytes took a quarter of the loading time on the phone's runtime.
- **Tracks are code.** A short vocabulary of road pieces builds surface, walls, supports, signs, scenery and collision from one
  description. The scene file only holds camera, sun and one component.
- **Settings files are generated** by `lab unity`, with stable identifiers. After adding or removing a file under `Assets`, run it
  again. Changes made in the Unity editor are kept, unless it is run with `force`.
- **The medal times come from a program**, not from taste: a search improves the driving line until nothing more is found.
- **Shaders must survive 16 bit arithmetic.** Phone chips compute everything declared `half` with 16 bits, computers do not.
  Positions, distances and directions made of positions are `float`; `lab phonepack half` imitates a phone chip.
  Values that come from the corners of a triangle are limited again in the pixel stage (`OcTame`): at the edge of a triangle
  multisampling reads them slightly outside of it, where they can be negative or far too large.
- **Shadow offsets follow the size of a shadow map pixel**, like in the render pipeline of Unity, plus an offset that grows with
  the slope towards the sun. A fixed distance was too small for the far cascades and drew fine lines on flat surfaces.
- **Only ground that can shade something is drawn into the shadow maps** (`GroundShade`): the triangles behind which light comes out of the earth again.
  That is a fifth of them; a picture became a quarter to a third cheaper, and `lab shade` proves that no point of a road lost its shade. Light that
  stays in a mountain for more than 450 m counts as gone, or far ranges would darken whole valleys.
- **On touch screens the throttle is automatic** and braking always wins, so two thumbs are enough: one steers, one brakes.
