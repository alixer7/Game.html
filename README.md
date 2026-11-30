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

## Verify the port

```bash
# 1. (optional) regenerate golden data from the original C++ sources (needs g++ and Boost headers)
tools/reference/build.sh

# 2. run the C# port against it
cd tests/Core.Tests && dotnet test
```

## Try it in Unity (phase-1 sandbox)

1. Open `UnityProject/` in Unity 6000.0 LTS.
2. When asked, enable the new **Input System** (Project Settings → Player → Active Input Handling → *Input System Package* or *Both*).
3. Create an empty scene, add an empty GameObject, attach `BallSandbox`, then press Play.
   Keys: Space / 1 / 2 / 3 / 4 shoot, R resets.

## Licences

The original game and the Blunted2 engine are public domain (Unlicense).
`fastapprox` is © Paul Mineiro (BSD); its licence text is kept in `Core/Blunted/FastApprox.cs`.
