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
cd tests/UnityCompileCheck && dotnet build
```

## Try it in Unity

1. Open `UnityProject/` in Unity 6000.0 LTS.
2. Menu **Gameplay Football → Import Game Data...**, then select the game's data folder (the folder that
   *contains* `media/`, e.g. from `League-Soccer-Android-Source.zip`). Files are copied unchanged:
   textures become Unity textures, everything else goes to `UnityProject/GameData/`.
3. Create an empty scene, add an empty GameObject, then attach one of:
   * `HumanoidSandbox` - the ported player (animation selection, physics, ball touches) with the ported ball on a
     pitch with goals. Drag the on-screen joystick (or WASD/arrows, Shift = sprint) to run and dribble; buttons (or
     Space / E / F) for pass, high pass and shot; "Roll ball in" / "Cross" to receive a ball. "Pause at touch" stops on
     the exact frame the foot touches the ball, "Step 10 ms" advances one frame.
   * `AnimationSandbox` plays any of the 1452 animations on the skinned player at 100 Hz. For kicks, passes and
     traps, the ball waits at the animation's touch position and leaves exactly at its touch frame
     (use 1/4x or 1/20x speed to watch it).
   * `BallSandbox` runs the ported ball physics (shots, curl, post, crossbar).
4. Press Play. Everything is driven by on-screen buttons (mouse or touch).

Player builds (Android etc.) get the data through `Resources/GameDataPack.bytes`, generated automatically
before every build.

## Licences

The original game and the Blunted2 engine are public domain (Unlicense).
`fastapprox` is © Paul Mineiro (BSD); its licence text is kept in `Core/Blunted/FastApprox.cs`.
