# Test bench

`Tools/Lab` contains the complete game core and everything needed to judge it without Unity: a renderer that compiles the
project's own shaders, artificial drivers, and measuring tools. It needs .NET 8, and Mesa or a graphics card for pictures.

```
cd Tools/Lab
dotnet build -c Release
dotnet bin/Release/net8.0/lab.dll <command>
```

| Command | What it answers |
|---|---|
| **Driving** | |
| `check` | Is the simulation deterministic? Do walls, loops, slopes, restart and recovery behave? Are fast taps never lost? |
| `bench`, `bench slide <surface>`, `bench hold <surface> <km/h>` | acceleration, braking, turning circles; when a held slide pays; what it takes to hold one |
| `bench tm`, `bench swing`, `bench pillar` | our car next to the one of the Summer 2026 campaign per ground and speed: pull, turning, slides, lifting, landing; how a slide swings from one side to the other; a post hit off its middle |
| `crash`, `crash quiet`, `crash perch`, `crash contain`, `crash verge` | several thousand collisions against requirements: rebound, spin, speed kept, cars stuck on borders, cars leaving the track, cars with two wheels over an open edge |
| `bumps`, `bumps walls` | what rollers, humps, moguls, teeth and dips cost at every speed; how high a car climbs on slopes |
| **Tracks** | |
| `report <track> [seconds]` | headroom (`LOW`), what stands inside a lane (`INTRUDER`: every one of them must be meant), kinks, jumps, crossing roads. `0` seconds: the structure only |
| `lips [track…]` | flies every gap at the slowest speed it is made for: does ground stick up into that path? A hand's breadth behind a lip throws a car metres into the air |
| `gates [track…]` | every checkpoint: width of its opening, free ground to both sides (a star marks gates a car can pass beside), speed it was planned for and speed of a new start. Lines with `!!` need work: a post in the lane of another part of the way, a gate that counts on an earlier part of the way, a post within 7 m of a stored line |
| `seams [track…]`, `seams <track> at <road> <s0> <s1> <x>` | feels every road along five lines and lists steps above 6 cm and missing ground: joints between a road and a square, holes, thin posts. It also names houses and walls that stand on a road's width |
| `legs <track> [from cp] [to cp] [km/h] [corner scale] [every] [plain]` | drives every section from its checkpoint as after a respawn, at respawn speed and at the planned one. A section that fails here is a trap |
| `coast <track> <checkpoint> <km/h>`, `channel <track>` | how a car rolls on without its engine; how an ice channel carries |
| `measure <track> [detail]`, `measure rules [track…]` | the figures of the campaign study for one of our tracks; the rules S1 to S14 of `Summer2026.md` in one line per track |
| `landcheck <track> [rays]` | is the ground closed (`gaps` must be 0), and does what the car feels match the height field? |
| `land`, `cut <track> x0 z0 x1 z1 [every]`, `paints <track>` | height and slope of the ground at a place, along a line; its painted areas |
| `grade <track>[:route] <seconds>` | the rules of `TrackStudy.md`: searches a line, drives it carefully and with forty unsteady hands. With `0` seconds it checks the stored line only |
| `grade <track> falls <metres> [ticks]` | the last moments of an unsteady run that fails near that place |
| `grade <track> slow <from> <to>` | speed, place and slide angle of the best, the careful and the slowest runs side by side |
| `ride <track> <metres>`, `grade <track> wall <metres>` | does the slope outside a bend pay? |
| `trace <track> stored <s> <s>`, `line <track> <from> <to> [step] [route=N]`, `nodes`, `marks`, `spans`, `near`, `plan` | raw data: the car tick by tick, the driven line, the geometry, its named places, its stretches, the collision triangles round a point (`near <track> at x y z r` for any point), positions for scenery |
| `map <track> out.png [scale]` | the whole track from above with heights, grounds, roads, line and checkpoints |
| `best <seconds> <threads> [track]`, `best time [track…]` | searches a faster line and stores it in `Lines/`; drives the stored lines on the tracks as they are now. A line that hits something stays there: look at its speeds (`line`) before believing the time |
| `crowd [track…] [n=48] [seed=1]` | how beginners, average and good drivers get around with respawns, and where they lose it |
| `crowd <track> show=<place> [skip=K] [rows=N]`, `… one=K lines=N`, `… lane=S0-S1` | the last moments before the K-th driver fails at a named place, tick by tick; the whole run of one driver; where across the road all of them drive |
| `medals [track…]`, `ghosts` | records the medal ghosts, lists them. The apex is the best line; the others are the same line at a lower pace or, where that fails, a clean run by one of the crowd |
| **Pictures and the whole game** | |
| `shot neon-tide -1 out.png 960x432 s:260` | a picture from any point: `s:` the driver's view at a distance, `r:` beside a road, `e:` from anywhere |
| `game out.png 1600x720 2 track:first-light go bot wait:5 shot` | plays the real game loop with menus and HUD, takes pictures or films |
| `stage out.png 1200x540` | runs the Unity layer against a stand-in engine |
| `shaders <Graphics repository>/Packages` | compiles every shader variant with the real URP includes |
| `unity` | writes all .meta files, pipelines, scene and settings, and checks them. Run it after adding or removing a file under `Assets` |
| `audio` | synthesises all sounds and music |
| `load switch [times]` | chooses other tracks while one is being built; in the end the one asked for last must be on screen, complete |
| `load [live] [track…]` | how long a track takes to build, step by step, its memory, and a checksum of the finished world; `live`: memory in use after each step |
| `shade [track…] [where]` | traces the light from thousands of points on the roads to the sun, and says whether the ground kept for the shadow maps still shades exactly the same points; `where` lists the shaded stretches |
| **Phone player** | |
| `phonepack`, `phone` | packs data for the phone player (and says when a texture there is older than the project's), runs it without a phone |
| `phonepack half <file>`, then `phone` with `OC_SHADERS=<file>` | shows the picture with the 16 bit arithmetic of phone chips |
| `phone … cost:SECONDS` | what a frame costs the processor: game, scene, sound |
| `phone … draw:SECONDS` | what drawing costs, with draw calls and triangles. The processor plays the graphics chip here, so the time is only good for comparing two versions |
| `phone … tally:SECONDS` | which materials the triangles of a race belong to, separately for the view and for each shadow map |
| `phone … scan:SECONDS` | drives on and searches the unfinished picture for impossible values (not a number, infinite, negative), then names the object that drew them |
| `monkey SECONDS SEED` | plays the phone player at random: taps, drags, many fingers, back key, leaving the app, hitches, new starts; on a failure it prints the last events |

## How a track is judged

`grade` prints one line per rule and `--` in front of every rule that is broken.

- **The line** comes from a search: an elastic band for the first guess, then thousands of simulated runs that change offsets,
  braking points, slides and the side of every hole. `best` runs four of them side by side, mixes their best parts and starts
  from the line that is stored.
- **The careful run** is what a sensible person drives: the fastest finishing one of fifteen combinations of pace (86 to 70 %) and
  line (the searched one, half of its corrections, the plain racing line), without slides on purpose.
- **Unsteady hands** are forty runs on the best line with late reactions, a wrong idea of every corner's speed and a hand that is
  never still. A single fall ends the run.
- **The crowd** (`crowd`) are 48 people who race to the finish and use the checkpoints like anybody would. They react after 0.05 to
  0.13 s, misjudge every corner, keep away from edges the more the faster they go, commit to jumps, and after a mistake they plan
  anew and take that place with more care. A beginner knows only the
  plain course of the road, an average driver half of the expert's corrections, a good one all of them; nobody slides or brakes inside a loop.
  Half of them follow the lane, the others aim at a point ahead, because nobody knows how people do it. The list of places shows both (`5 + 8`): where only one kind fails, it is the driving; where both do, it is
  the track. Goal: no respawns on the easy tracks, about one per run on the hardest, and no place that stops both kinds again
  and again.
- The artificial driver never reverses. Standing in front of a block counts as stuck for it, a person would back out.

Search and judgement need all cores. Run one track at a time; two at once find worse lines and hit time limits.

`python3 Tools/Lab/sparkle.py picture...` counts single pixels that are much brighter than everything around them, and says where
they gather. Such dots flicker while driving: usually a bright line or surf that has become thinner than a pixel.

`Tools/Unity/ApiCheck` compiles the Unity scripts against Unity's published assemblies, for the editor, Android and iOS.
In that folder: `dotnet build RuntimeCheck.csproj -p:Player=Editor` (then `Android`, `iOS`) and `dotnet build EditorCheck.csproj`. Judge it by the exit
code: with a wrong option the build ends at once without printing an error, which looks like success when only errors are counted.
`Tools/Unity/check_files.py` compares the generated settings with files written by Unity itself.

## The runtime of phones

The Android player runs on Mono, which is several times slower than the desktop runtime. To measure with it on a computer:

    dotnet publish -c Release -r linux-x64 --self-contained -p:UseMonoRuntime=true -o bin/Mono/net8.0
    bin/Mono/net8.0/lab load
    bin/Mono/net8.0/lab phone out.png 320x144 1 track:crown go bot wait:4 cost:20

The checksums of `load` must be the same on both runtimes: every phone has to build exactly the same track.
