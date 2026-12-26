# Status

Read this first when picking the project up again. Update it with every larger change.

## Objective

A 3D arcade racing game for phones, made with Unity, in the spirit of modern Trackmania but with its own tracks, assets and
look. In this order: track design and engineering, driving physics, modern graphics. Then precise touch controls, time-trial
play that makes one want to restart, and a stable 60 frames per second on a Snapdragon 8 Gen 3 with settings for weaker phones.
It is not finished because it runs. It is finished when it feels and looks like a professional game.

## Under way: first major update (tracks and physics)

The request is stored word for word in `Requirements.md`, the study behind it with the rules for tracks in `TrackStudy.md`.
This table is the working memory of the update. Update it with every commit that finishes something.

| Part | State |
|---|---|
| Study of modern Trackmania, 2026 campaigns above all | done: `TrackStudy.md`, rules R1 to R12 |
| Collisions: heavy, little rebound, no needless spin | done, `lab crash` measures it |
| Driving: grip, drift, wet and icy tyres, landing, uneven roads | done; still open: signs in the HUD, effects, `Driving.md` |
| Road parts: slopes, tall walls, holes, humps, moguls, twist, teeth, patches, fins, gates, wedges, pools, half loops | done |
| Stadium "Crest Arena" at four times of day | first version done; still open: supports, infield, crowd sound, fewer draw calls |
| New tracks | all eight arena tracks pass all rules (table below); still open: pictures from every corner, best lines with the longer search |
| Old six tracks | to be reworked with the new parts, no moving obstacles |
| Best lines, medals, ghosts | outdated by the new physics, renew at the end |
| Baked light | shaders are ready for it, the baker is still missing |

The arena tracks, in the order of the campaign. "Steady" is the share of 40 unsteady artificial drivers that finish without a fall,
"careful" how much longer a run without drifting and with early braking takes than the best line.

| Track | Difficulty | Length | Best line | Careful | Steady | Theme of the track |
|---|---|---|---|---|---|---|
| Kickoff | 1 | 1982 m | 26.7 s | +34 % | 98 % | first drift, first boosters, first wall |
| Clay Court | 2 | 2357 m | 35.0 s | +32 % | 73 % | clay: long drifts, humps, a giant clay wall |
| Patchwork | 2 | 2162 m | 29.4 s | +28 % | 73 % | surfaces change under the car, plastic, strips of better ground |
| Wallflower | 3 | 2160 m | 29.9 s | +24 % | 93 % | walls, missing floor, magnet road, night |
| Cold Shoulder | 3 | 1990 m | 30.2 s | +21 % | 75 % | snow, ice channel, icy tyres |
| Undertow | 3 | 2180 m | 31.4 s | +14 % | 93 % | water: fast cars skim, slow cars sink; engine off |
| Needlework | 4 | 3200 m | 44.4 s | +16 % | 100 % | gates, pillars, fins at rising speed |
| Zenith | 5 | 4400 m | 56.2 s | +17 % | 98 % | loops with missing road, magnet ceiling, everything learned before |

How a track is made: write it with the road vocabulary, then `lab grade TRACK 30` (best line, cautious run, 40 unsteady runs, all
rules) and `lab report TRACK` (headroom, clearance, kinks) until both are clean, then look at pictures (`lab shot`).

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

- **Phone player on an emulated Android phone:** installs, starts, shows menu and track, drives with touch steering, pauses when
  the app is left, continues after returning, installs over an older version, no graphics errors in the log. The emulator has no
  graphics chip, so it says nothing about speed.
- **Random play:** the phone player survives hours of game time with random taps, drags, many fingers, hitches, leaving and
  new starts (`monkey`). This found and fixed a crash after a finger that touched and lifted within one frame.
- **Unity layer:** all scripts compile for editor, Android and iOS; every shader variant compiles with the real pipeline
  includes; `lab stage` runs the layer against a stand-in for the engine.
- **Tracks:** every track is finished by 36 imperfect artificial drivers and by the reference driver, results repeat exactly.
- **Pictures:** no broken pixels while driving through all six tracks (`scan`). With imitated 16 bit arithmetic they look the same.
- **Computing time on the phone's runtime:** game, scene and sound need less than a millisecond of 16.6 per frame on the
  development computer, tracks load there in one to two seconds.

## Not verified yet

These need a Unity editor or a real phone, which the development environment does not have:

- The project has not been opened in a Unity editor yet. Scripts are compiled against Unity's published assemblies for the
  editor, Android and iOS, every shader variant is compiled with the real pipeline includes, and every generated settings file
  is compared with files written by Unity. A first import can still show something these checks cannot see.
- Frame rate, heat and memory on a real Snapdragon 8 Gen 3. Budgets are set from counted draw calls and triangles.
- How the touch controls feel under a real thumb. Sensitivity and response curve are first guesses made by calculation.

## Next

1. Feedback from the first trial: controls, camera, difficulty, frame rate.
2. Baked light: soft shadows and bounced light in every place, computed by the lab and shipped with the game.
3. Polish list below.
4. More to come back for: daily goals, sharing ghosts, a track editor built on the same road vocabulary.

## Known issues

- First Light: the dirt cut is about one second faster than the road, half of that would be enough.
- Azure Coast: the ground texture repeats visibly on some far hillsides.
- The village houses on the coast are plain, grandstands have blank side walls.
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
