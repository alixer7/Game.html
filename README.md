# League Soccer → Unity

Porting the football game (based on **Gameplay Football** by Bastiaan Konings Schuiling, engine *Blunted2*,
C++) to **Unity 6 / C#**. The goal is identical gameplay: same assets, same logic, same physics and rules.

* 📄 **Plan and progress:** [`docs/MIGRATION_PLAN.md`](docs/MIGRATION_PLAN.md) (Arabic)
* 🔧 **Porting rules:** [`UnityProject/Assets/GameplayFootball/Core/PORTING_NOTES.md`](UnityProject/Assets/GameplayFootball/Core/PORTING_NOTES.md)

## Layout

| Path | Content |
|---|---|
| `UnityProject/` | Unity project (open this folder in Unity Hub, Unity 6000.0 LTS) |
| `UnityProject/Assets/GameplayFootball/Core` | Simulation in plain C# (no UnityEngine), original coordinate system |
| `UnityProject/Assets/GameplayFootball/Runtime` | MonoBehaviours: fixed 10 ms loop, rendering, input |
| `UnityProject/Assets/GameplayFootball/Tests` | Tests, runnable in Unity's Test Runner **and** with `dotnet test` |
| `tools/reference` | Builds the **original C++** code and generates golden data |
| `tests/Core.Tests` | `dotnet test` project that compiles Core and compares it with the golden data |
| `tests/UnityCompileCheck` | type-checks Runtime + Editor code against Unity's API reference assemblies (no Unity needed) |
| `UnityProject/GameData/` | the ORIGINAL game data (created by the importer; outside `Assets` on purpose) |

## Verify the port

```bash
# 1. (optional) regenerate golden data from the original C++ sources (needs g++, clang++ and Boost)
tools/reference/build.sh

# 2. run the C# port against it
cd tests/Core.Tests && dotnet test

# 3. type-check the Unity layer (Runtime + Editor) without Unity
cd tests/UnityCompileCheck && dotnet build && dotnet build -p:InputBackend=legacy
```

## Play it in Unity

1. Open `UnityProject/` in Unity 6000.0 LTS.
2. Get the game data. Either the League Soccer data (from `League-Soccer-Android-Source.zip`), or the public data of the
   original game: download <https://github.com/google-research/football> (Code > Download ZIP) and use its folder
   `third_party/gfootball_engine/data`.
3. Menu **Gameplay Football → Import Game Data...**, select that data folder (the one that *contains* `media/`) and
   press Import. Images become Unity textures, everything else goes to `UnityProject/GameData/`.
4. Menu **Gameplay Football → Create Match Scene**, then press **Play**.
5. Pick the teams, your side (or watch AI vs AI), the gameplay (**Modern** or **Classic**), difficulty and match
   length, then **Kick off**.

### Gameplay: Modern and Classic

* **Modern** (default) is made for phones: free 360-degree control of your player, faster response, an analog
  stick (half pushed = jog), at most 10% aim assistance for passes and shots (the power bar and the stick decide),
  realistic top speeds and body masses. Details and measurements: `Core/PORTING_NOTES.md` §11.
* **Classic** is the original game, bit for bit.

### Phone build (Android)

1. Menu **Gameplay Football → Configure Android Phone Build** (landscape, IL2CPP ARM64, frame pacing, full screen).
2. File → Build Settings → Android → Build. Set your package name, icon and signing first.

The layout is measured in millimetres inside the screen's safe area, so buttons have the same size under the thumb
on every phone (made for 19.5:9 / 120 Hz phones such as a 6.8" 3120 x 1440 display). On the pitch: a marker with
the name above your player, a ring at his feet, an arrow showing where the stick points, and the power bar while
a pass / shot button is held. Before publishing see [`docs/RELEASE_CHECKLIST.md`](docs/RELEASE_CHECKLIST.md).

Controls (the original defaults):

| | Keyboard | Gamepad (Xbox layout) | Phone |
|---|---|---|---|
| move | arrows | left stick / d-pad | floating analog stick (left half) |
| short pass / press | S | A | PASS |
| high pass / slide | A | B | LOB |
| shoot / team press | D | X | SHOOT |
| through ball / keeper rush | W | Y | THROUGH |
| sprint | E | RB | SPRINT |
| dribble / jockey (+ sprint: knock on) | C | RT | SKILL / JOCKEY |
| switch player | Q | LB | SWITCH |
| pause | Esc | | II button / back button |

Hold a pass/shot button longer for more power. Without a League Soccer database the game uses a small built-in
database with four fictional teams (`tools/data/make_default_db.py`).

Not there yet: sounds (the public data has none), goal replays (the match shows "GOAL!" instead), the original's menus
and league mode.

### Sandboxes

Attach one of these to an empty GameObject instead of the match:
* `HumanoidSandbox` - one ported player with the ball (joystick / keyboard, pass, high pass, shot, "pause at touch").
* `AnimationSandbox` plays any of the 1452 animations at 100 Hz, the ball leaving the foot at the touch frame.
* `BallSandbox` runs the ported ball physics (shots, curl, post, crossbar).

Player builds (Android etc.) get the data through `Resources/GameDataPack.bytes`, generated automatically
before every build.

## Screenshots without Unity

`tools/render/render.sh <out dir> <team1> <team2> <seed> <human side> <steps>` plays a match with the C# port and
draws chosen steps with the original camera, stadium, kits and skinned players (three.js in headless Chromium).
Add `mobile` for a 3120 x 1440 phone preview with the modern gameplay and a mock-up of the touch controls and the
on-pitch overlay.

## Licences

The original game and the Blunted2 engine are public domain (Unlicense).
`fastapprox` is © Paul Mineiro (BSD); its licence text is kept in `Core/Blunted/FastApprox.cs` and shown in the game
(menu > Licences). Full list: [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md). The original data's real club logos
/ kits and sponsor boards are not used (the importer skips them by default).
