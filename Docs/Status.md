# Status

Read this first when picking the project up again. Update it with every larger change.

## Objective

A 3D arcade racing game for phones, made with Unity, in the spirit of modern Trackmania but with its own tracks, assets and
look. In this order: track design and engineering, driving physics, modern graphics. Then precise touch controls, time-trial
play that makes one want to restart, and a stable 60 frames per second on a Snapdragon 8 Gen 3 with settings for weaker phones.
It is not finished because it runs. It is finished when it feels and looks like a professional game.

## First major update (tracks and physics): version 0.2, handed over for a trial on 27 December 2026

The request is stored word for word in `Requirements.md`, the study behind it with the rules for tracks in `TrackStudy.md`, the
tracks themselves in `Tracks.md`, the car in `Driving.md`. This table is the working memory of the update.

| Part of the request | State |
|---|---|
| Study of modern Trackmania, 2026 campaigns above all | done: `TrackStudy.md`, rules R1 to R12, and what building the tracks taught |
| Collisions: heavy, little rebound, no needless spin | done; `lab crash` measures it with several thousand impacts |
| Driving: grip, drift, slipdrive, wet and icy tyres, water, walls, landing, uneven roads | done; `Driving.md` |
| Road parts: slopes, tall walls, holes, humps, moguls, twist, teeth, patches, fins, gates, wedges, pools, half loops, engine gates | done |
| Stadium "Crest Arena" at four times of day, with infield, supports, crowd (also to be heard) and evening sky | done |
| Eight new tracks in the stadium | done, all rules pass |
| Six old tracks rebuilt with the new parts, nothing moves any more | done, all rules pass |
| Difficulty balance, tested by 48 simulated people on every track (`lab crowd`) | done: no respawns on the easy tracks, about one per run on the hardest |
| Tips during the first runs of a track, placed by the track itself (`Road.Tip`) | done |
| Records of the first version are dropped, its settings kept (`Profile.Edition`) | done |
| Menu with two series, tyre states and slipdrive in the HUD, effects for them | done |
| Best lines, medals, ghosts | renewed with the final physics; a second road through Neon Tide has its own line |
| Baked light | shaders are ready for it, the baker is still missing |

The numbers of every track stand in `Tracks.md`. How a track is made and judged: `Tracks.md` and `Testing.md`.

## The first version, as the user tried it

| Part | State |
|---|---|
| Driving physics | complete, deterministic, checked automatically |
| Tracks | six, playable and tested with 36 imperfect artificial drivers each; reference lines searched by a program |
| Rules | time trial, checkpoints, five ghosts per track, records, medals, restart in an instant, recovery at checkpoints |
| Look | six places with their own light, sky, ground and architecture; reflections, shadows, glow, weather, skid marks, sparks |
| Car | own model, eight paint schemes |
| Controls | slide, buttons or tilt; sensitivity, response, size, transparency, side; gamepad and keyboard |
| Sound | engine, tyres, wind, places, menu and race music, all made for this game |
| Unity project | complete: scene, editor preview, pipelines for four quality levels, Android and iOS settings, icons |
| Phone player | Android app without Unity for quick trials, same game code |

## Verified so far

- **Fairness of the tracks:** all fourteen pass every rule of `lab grade`. 48 simulated people with slow reactions, unsteady hands
  and wrong guesses finish every one of them. Two ways of steering are simulated, so that a weakness of the simulation is not mistaken for one of the track.
  This found and fixed: humps that rolled the car over, cars that slid along on their belly for ten seconds, a jump without an
  engine that slow drivers could not reach, windows in a wall that asked for more than the tyres can give, a landing with less
  than a second to line up for what comes next.
- **Phone player on an emulated Android phone** (version 0.2): installs over version 0.1, starts, shows menu and track, starts the
  race by touch, pauses when the app is left, continues after returning, no graphics errors in the log. The emulator has no
  graphics chip, so it says nothing about speed.
- **Drawing cost against the first version, whose speed the owner was happy with:** the heaviest place is now 1.41 million triangles
  in 646 draw calls (Zenith), it was 1.36 million in 581 (Whiteout). On average the stadium tracks draw 0.24 to 0.98 million, the
  old tracks drew 0.19 to 1.01. The night versions are the lightest, they have no sun shadows.
- **Random play:** the phone player survives hours of game time with random taps, drags, many fingers, hitches, leaving and
  new starts (`monkey`). This found and fixed a crash after a finger that touched and lifted within one frame.
- **Unity layer:** all scripts compile for editor, Android and iOS; every shader variant compiles with the real pipeline
  includes; `lab stage` runs the layer against a stand-in for the engine.
- **Pictures:** no broken pixels while driving through the tracks (`scan`). With imitated 16 bit arithmetic they look the same.
- **Computing time on the phone's runtime:** game, scene and sound need less than a millisecond of 16.6 per frame on the
  development computer, tracks load there in one to two seconds, the big stadium ones no slower than the others. Both runtimes
  build exactly the same tracks (checksums).

## Not verified yet

These need a Unity editor or a real phone, which the development environment does not have:

- The project has not been opened in a Unity editor yet. Scripts are compiled against Unity's published assemblies for the
  editor, Android and iOS, every shader variant is compiled with the real pipeline includes, and every generated settings file
  is compared with files written by Unity. A first import can still show something these checks cannot see.
- Frame rate, heat and memory on a real Snapdragon 8 Gen 3. Budgets are set from counted draw calls and triangles.
- How the touch controls feel under a real thumb. Sensitivity and response curve are first guesses made by calculation.

## Next

1. Feedback from the trial of version 0.2: driving, collisions, difficulty of each track, controls, frame rate in the stadium.
2. Baked light: soft shadows and bounced light in every place, computed by the lab and shipped with the game.
3. Polish list below.
4. More to come back for: daily goals, sharing ghosts, a track editor built on the same road vocabulary.

## Known issues

- Azure Coast: the ground texture repeats visibly on some far hillsides.
- The crowd and the arena's sounds are synthesised and were only checked by measurement, not by ear.
- Untested road parts, not used on any track yet: kicker, wind zone, Immelmann turn.

## Decisions

- **The core knows no engine.** Physics, tracks, scenery, rules and menus are plain C# in one assembly. They can be tested in
  seconds, run identically everywhere, and Unity only shows the result.
- **Own physics instead of PhysX.** Time trials need the same result for the same input on every device. Fixed 100 Hz steps, own
  trigonometry, no random numbers.
- **Ghosts store positions, not inputs.** Twenty positions a second with smooth interpolation: small files that stay valid when
  the driving model changes.
- **Loading uses all cores.** Ground heights and the choice of plant positions are independent questions and run in parallel
  (`Rows`); everything that throws dice keeps its order, so the world stays identical bit by bit.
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
- **On touch screens the throttle is automatic** and braking always wins, so two thumbs are enough: one steers, one brakes.
