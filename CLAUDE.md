# Overcrest

Arcade time-trial racing game for phones, Unity 6000.0 LTS with URP. The whole game is plain C# in `Assets/Overcrest/Core`; Unity only
shows it. There is no Unity editor in the development environment, so everything is tested with `Tools/Lab`.

Read first, in this order:

1. `Docs/Status.md`: what is done, what comes next, decisions, known issues. **Update it with every larger change.**
2. `Docs/Requirements.md`: the wishes of the project's owner, word for word. They decide.
3. `Docs/Summer2026.md` (study of the campaign, rules S1 to S14), `Docs/Update2.md` (what building on open land taught), `Docs/Tracks.md`
   (the twenty-four tracks). `Docs/TrackStudy.md` is the older study for roads in the air.
4. `Docs/Driving.md`: how the car behaves and why. `Docs/Testing.md`: the lab's commands.

Rules that are easy to break without noticing:

- `Core` must not know Unity and must compile as C# 9 for .NET Standard 2.1 (`dotnet build Tools/Core/Core.csproj`).
- The simulation is deterministic: no `System.Math` trigonometry (use `DM`), no random numbers without a seed, no frame time.
- Nothing on a track moves. No underside of anything may hang above a road where a car can get stuck (`lab report`, "headroom").
- After a change to a track: `lab report`, `lab grade`, then `lab best`, `lab medals`. After a change to the physics: `lab crash`,
  `lab check`, then all lines and medals. If old times lose their meaning, raise `Profile.Edition`.
- After adding or removing a file under `Assets`: `lab unity` (writes the .meta files).
- Positions and distances in shaders are `float`, never `half`; phones compute `half` with 16 bits.
- The signing key of the phone preview is not part of the repository and must never be.
