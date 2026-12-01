# Porting notes (C++ → C#) — rules every ported file follows

These rules exist so the C# Core behaves **identically** to the original game. They are enforced by the
golden tests (`tests/Core.Tests`, data from `tools/reference/build.sh`, which compiles the original C++).

## 1. Structure

* `Core/` has **no UnityEngine reference** (`noEngineReferences: true`). Rendering, audio, input and
  files are reached through interfaces/events that `Runtime/` implements.
* Coordinate system inside Core = original: **Z up, right-handed**, X along the pitch length.
  Conversion to Unity happens only in `Runtime/CoordinateConversion.cs`.
* The simulation advances in fixed **10 ms** steps (`GameDefines.timeStep_ms`). One animation frame = one step.
* Function, field and enum names are kept as in C++ (including lower-case helpers like `clamp`,
  `NormalizedClamp`, `signSide`) so files can be compared line by line. Game files use
  `using static GameplayFootball.Blunted.BluntMath;` and `using static GameplayFootball.GameDefines;`.

## 2. Value types

* `Vector3`, `Quaternion` and `Matrix3` are **mutable structs** (C++ value semantics). Never call a mutating method
  (`Normalize`, `Rotate2D`, `Set`...) on a property or a readonly field, because C# would mutate a copy.
* `coords[0..2]` maps to `x, y, z`; `elements[0..3]` maps to `x, y, z, w`. Indexers exist as well.
* **The C++ `Quaternion()` is the identity; C# `default(Quaternion)` is all zeros.** Every quaternion that is
  default-constructed in C++ (fields, locals, arrays) is explicitly initialised with `Quaternion.Identity`.
* `Matrix3` uses 9 fields, not an array, because an array inside a struct would be shared between copies.
* C++ implicit conversions such as `Vector3 v = 0;` and `GetNormalized(0)` work through `implicit operator Vector3(float)`.
* Operators that are only defined as members in C++ (`Vector3 = Quaternion`, `Quaternion = Vector3`) become
  `Vector3.FromQuaternion(q)` and `Quaternion.FromVector(v)`.

## 3. Floating point — the libm overload rule (important!)

The game ships on **Android, built against libc++**. In libc++, `<cmath>` puts the float overloads of the C math
functions in the global namespace. So in the original:

| C++ expression | resolves to | C# port |
|---|---|---|
| `sin(f)`, `sqrt(f)`, `atan2(f, g)`, `acos(f)`, `pow(f, 0.7f)` (all args float) | **float** functions (`sinf`...) | `MathF.Sin`, `MathF.Sqrt`, `MathF.Atan2`, `MathF.Acos`, `MathF.Pow` |
| `cos(Y / 2.0)`, `sqrt(someDouble)`, `acos(someDouble)` (any double arg) | double functions | `Math.*` and then narrow where C++ narrows |
| `pow(f, 2)` (int exponent) | C++11 promotes to **double** | `(double)f * f` (exact) |
| `fabs(f)` | float | `Math.Abs(float)` |
| `fmod(f, g)` | `fmodf` (exact) | `f % g` on floats (same truncating semantics) |
| `abs(1.0 - d)` (Quaternion::Normalize) | double `abs` in libc++ | `Math.Abs(double)` |

> With libstdc++ (Linux GCC builds) these rules are only true in files that include `<math.h>` (via
> `libs/fastapprox.h`), and `abs(double)` silently truncates to `int`. The reference harness forces the libc++
> behaviour for every translation unit (`tools/reference/stubs/libc_semantics.hpp`).

* Operator precision is otherwise plain IEEE single precision, exactly like C++ on x86-64/ARM64 SSE/NEON.
  The reference harness is built with `-ffp-contract=off`. Note that Android ARM64 clang may emit FMA by default,
  which differs from this by ≤1 ulp per operation and has no gameplay relevance.
* **`fastapprox` functions (`fastpow`...) are ported bit-exactly and must never be replaced** by `MathF.Pow`.
  They are approximations (error up to ~1%), and the Magnus effect and AI were tuned with them.
* String ⇄ number conversions use `CultureInfo.InvariantCulture`. `atof` becomes double parse then narrow,
  and `%f` becomes `F6` on the double value.

## 4. Random numbers

`BluntMath.random(min, max)` reproduces `boost::mt19937` + `boost::uniform_real<float>` **bit-exactly**, as verified
against Boost. The generator is process-global, like the original. `randomseed(uint)` exists for tests and replays.
The **order** of `random()` calls is kept as in C++ (for example, `Ball.TriggerBallTouchSound` draws a pitch
even though the pitch is only used by audio).

## 5. Preserved original bugs (do NOT "fix" during the port)

| Where | Bug | Why it is kept |
|---|---|---|
| `Quaternion operator !=` | compares `fac.x` with `y` in the 2nd term | Faithfulness. Any later fix goes behind a flag. |
| `Ball` net code | `woodworkTensionBiasInv` uses momentum.x instead of position.x | Changes the net feel. |
| `Quaternion.GetInverse` | divides by the norm, not the norm² | Same results for unit quaternions. |
| `Humanoid.NeedTouch` | first test is `FloatToEnumVelocity(vel != idle)` (comparison inside the conversion) - never true | Changes which ball-control anims are chosen. |
| `Humanoid.Process` (interfere) | `SetRotation(x, y, 0.3f * ...)` passes the bias as the z rotation (bias stays 1) | Changes the ball spin. |
| `Humanoid.Process` (shot) | the AI-refined shot direction is computed but `GetShotVector` reads `touchInfo.desiredDirection` | Faithfulness. |
| `HumanoidBase.AddTripCommandToQueue` / `GetBasicMovementCommand` | ignore their direction argument (use member / current direction) | Faithfulness. |
| `Match.CheckBallCollisions` | the body-part list is declared outside the player loop and never cleared: a player near the ball is also tested against earlier players' body parts | Changes deflections. |
| `TeamAIController.Process` | the "slacking teammate" offside line is computed for the team itself (`abs(team->GetID())`); the opponent check adds `movement * 0.15` but stores `movement * 0.1` | Changes the defensive line. |
| `DefaultMidfieldStrategy` / `DefaultOffenseStrategy` | `attackBias` is clamped to 0.7 / 0.6 but runs need `> 0.9` / `> 0.7`: `makeRun` is never true | Faithfulness. |
| `TeamAIController.CalculateDynamicRoles` | the goalie-removal loop never advances: hangs unless the goalie is the first active player. The port removes nothing instead of hanging | Only differs where the original freezes. |
| `ValueHistory.GetAverage` (possession side) | on an empty list the original dereferences the list sentinel (undefined; reads the size field = 0) | The port returns 0, what both libstdc++ and libc++ produce. |
| `Referee.TripNotice` | severity divides by the touch frame (0 gives NaN/inf, which clamps through) | Faithfulness. |
| `ElizaController.Reset` | does not call `PlayerController::Reset` | Faithfulness. |

## 6. Allocation

The original allocates freely (`std::list`, `new MentalImage` each step). On mobile the port avoids per-step GC
allocations where this does not change behaviour (for example `RingBuffer<T>` instead of `std::list` for bounded
histories). Iteration order and capacity semantics stay identical.

## 7. Verification status

| Module | Golden test | Result (Linux/glibc) |
|---|---|---|
| Vector3 / Quaternion / Matrix3 / BluntMath | `MathGoldenTests` (≈15k records) | **bit-exact** |
| fastapprox | `MathGoldenTests` | **bit-exact** |
| mt19937 + uniform_real | `MathGoldenTests` (2000 draws) | **bit-exact** |
| Ball physics (8 scenarios: roll, lob + backspin, curler, post, crossbar, net, high bounce, touch) | `BallGoldenTests` | **bit-exact** (positions, momentum, spin, orientation, 300-entry predictions) |
| `.anim` loader: Animation + FootballAnimationExtension + XMLLoader + string utils (296 files × plain/mirrored) | `AnimationGoldenTests` | **bit-exact** (frame counts, touch frames/positions, all derived velocities/angles/directions/feet, variables incl. `%f` round-trips, 131k interpolated keyframe samples incl. extrapolation) |

| Scene graph (Spatial/Node/Geometry/AABB) + ObjectLoader (`player.object`) | `SceneGoldenTests` | **bit-exact** (node order = joint order, local/derived transforms, body-part AABBs) |
| ASE loader (31 sub-meshes: limbs, fullbody, hair, ball) | `SceneGoldenTests` | **bit-exact** (hash over all positions/normals/uv/tangents/bitangents, materials) |
| Vertex-colour bone weights (`GetVertexColors`) | `SceneGoldenTests` | **bit-exact** (410 entries) |
| `Animation::Apply` (plain + in-game smoothing with offsets/history/base rotation) | `SceneGoldenTests` | **bit-exact** |
| `AnimCollection` (1452 animations incl. mirrored + autogenerated, variables, touches, quadrants) + `CrudeSelection` (192 queries) | `SceneGoldenTests` | **bit-exact** |
| Skinned fullbody preparation (`PrepareFullbodyModel`/`UpdateFullbodyModel`, 2 player heights) | `FullbodyGoldenTests` | **bit-exact** |
| Unity GPU skinning setup vs original CPU skinning (posed player) | `SkinningEquivalenceTests` | < 1 µm |
| `HumanoidBase` + `Humanoid` + `humanoid_utils` + `MentalImage` (ball part): 7 scenarios - run, dribble, trap, short pass, high pass, shot, goalkeeper deflect + retain - 2650 steps, built with **clang++** | `HumanoidGoldenTests` | **bit-exact** every step: anim id/frame/touch frame/type, position, angle, movement, body direction, ball position/momentum, smuggles, retainer, last touch, hash of the whole skeleton pose after `Put()`, RNG state |
| Unity humanoid sandbox world (not original code) | `SandboxWorldSmokeTests` (dotnet only) | 2400 steps without errors, touches + shot happen |
| **Full match** (phases 4-5): Match, Team, TeamAIController, Referee, Officials, Player/PlayerBase/PlayerOfficial, Eliza/Human/Referee controllers + strategies, AIfunctions, MentalImage, HumanGamer, data classes + database (original SQLite 3.7.3), libhungarian, plus all of the above. 3 matches × 18000 steps: AI vs AI (4-4-2 vs 4-3-3) and twice a scripted human gamepad vs AI; goals + replay pause, corners, free kicks after fouls, throw-ins, goal kicks, kick-offs | `MatchGoldenTests` (dotnet only) | **bit-exact** every step: times, phase, play/set piece, possession player, referee buffer, ball, team possession amounts, camera, hash over every active player and official (anim, frame, function, position, movement, directions, time to ball, possession, marking, dynamic role); RNG state at the end. A 0.2 % change of one tactics constant fails at step 239 |
| Match with the real classes (not a comparison) | `MatchSmokeTests` (dotnet only) | 12000 steps; Release ≈ 660 steps/s, identical results in Debug and Release |

## 8. Data loading notes

* `Animation.Load(name, contents)` takes the file *contents*: Core never touches the file system, so the
  Runtime layer can feed it from TextAssets, Addressables or StreamingAssets on Android.
* `StringUtils.FormatFixed6` reproduces glibc `printf("%f")` exactly (round half to even on the exact binary
  value). .NET's `"F6"` rounds ties away from zero, which would change the stored variables for exact ties.
* **Animation load order**: the original iterates directories in file-system order (unspecified, platform dependent).
  Since an animation's index is its ID and selection uses stable sorts, the order matters for ties. The port loads
  files in sorted path order (as google-research/football does); the reference harness does the same.
* The Unity layer never feeds anything back into Core: Core poses the skeleton, `HumanoidView` copies the pose to
  bones; `FullbodyMeshBuilder` reproduces the original CPU skinning with GPU bind poses (verified, see table).
* Like the original, `ConvertToStartFacingForwardIfIdle` and `Mirror` turn the missing `balldirection`,
  `incomingballdirection` and `bumpdirection` variables into `"0.000000, 0.000000, 0.000000"` (or `-0.000000`).
  Game code that tests `GetVariable(...) != ""` sees exactly what it saw in C++.

## 9. Humanoid notes (phase 3)

* **Sorting.** The animation selection sorts candidate lists with `std::stable_sort` (or `std::list::sort`) and
  comparators of the form `rating(a) < rating(b)`. A stable sort by such a key has exactly one result, so
  `Utils/StableKeySort` computes each key once and runs a stable merge sort. Never use `List<T>.Sort` there (unstable).
  `CompareNumericVariable` rates in **double** (`fabs(atof(..) - float)`), the key is kept in double.
* **Context interfaces.** Until Match/Team/Player are ported (phases 4-5) the humanoid reaches them through
  `IHumanoidMatch` / `IHumanoidTeam` / `IHumanoidPlayer` / `IHumanoidController` (C++ signatures, default arguments,
  reference equality for pointer compares). C++ reference parameters that may stay untouched are `ref`, not `out`
  (`GetBestCheatableAnimID` only writes its results when it finds an animation; `AI_GetPass`).
* **Value copies.** `*previousAnim = *currentAnim`, `buf = animApplyBuffer` and `originatingCommand = command` are
  `CopyFrom()` / `Clone()` (classes in C#). `PlayerCommand.useTouchInfo` is not initialised by the C++ constructor;
  it is `false` here and every command with touch info sets it.
* **Put timing.** `PreparePutBuffers / FetchPutBuffers / Put` run once per step (MIGRATION_PLAN.md §3.12). The creation
  timestamp of the node smoothers is `HumanoidBase.DefaultCreationTime_ms` (later than the first snapshots, as in
  the original where players are created before the game clock is reset).
* **Argument evaluation order.** C# evaluates left to right like clang / the Android NDK; the humanoid reference is
  built with clang++ (GCC evaluates right to left, which changes `Vector3(random(), random(), random())`).
* **Asserts.** C++ `assert`s are no-ops in release builds; the port does not turn them into exceptions.
* **Release behaviour.** Where the original distinguishes debug and release (`IsReleaseVersion()`), the port follows
  the release path (e.g. "no applicable anim" -> `ResetPosition` instead of `exit(1)`).
* **Not ported (debug only):** debug pilons, `printf`/`Verbose()` output, the commented-out / `#if 0` code.
  `Humanoid.AdaptLegToTouchPos` is ported although the original disables it (`adaptLegToTouchPos = false`).

## 10. Match notes (phases 4-5)

* **Database.** `SqliteFile` reads the original `database.sqlite` (table b-trees, overflow pages, records) without
  native code; `Database.Query` interprets the SELECTs the game issues and returns text like `sqlite3_get_table`.
* **Random numbers.** The presentation code of the original shares the gameplay generator: `SetRandomSunParams`
  (7 draws at match start), `RandomizeAdboards` (one per adboard mesh), `GeneratePitch` (one draw: the mowing stripe
  width), the camera shudder in `UpdateIngameCamera`
  (2 per step, also while paused), `Ball::TriggerBallTouchSound` (only when the gain is audible, so the audio
  volume setting changes the sequence), `Player::SendOff`. All are kept, in the original order. Adboard files are
  sorted (the original uses file-system order). Adboard meshes are found by texture **file name** (`ad_placeholder*`):
  the original's resource manager names resources with `get_file_name`, not the full path.
* **Pause.** The match pauses itself 6 s after a goal (`OnExtendedReplayMoment`); the original's menu shows the
  replay and unpauses. Paused steps still draw camera random numbers, so the length of the pause is part of the
  result (the golden tests unpause right away, on both sides).
* **Input order.** `GameTask::ProcessPhase`: every HID device's `Process()` runs before `Match::Process()`.
* **Sorting.** `std::sort` of the tactical opponent list (danger factor) is a stable sort here; this can only
  differ for exactly equal danger factors.
* **Presentation outside Core.** Scene nodes, stadium, pitch texture, goal netting, GUI, sounds, replays and the
  referee's card geometry live in the Runtime layer, which reads the match state (camera, sun, excitement,
  messages, sound events, phase/replay signals).

## 11. Gameplay profiles (not in the original)

`GameplayProfile` (`Core/GameplayProfile.cs`), chosen with the configuration key `gameplay_profile` when the `Match`
is created (`Match.GetGameplayProfile()`, also in `HumanoidSettings.Profile`):

* **classic** (the Core default): the original game. Every change below is behind `profile.IsModern`, and the classic
  path computes exactly the original expressions; the golden matches (two with a human player) stay bit-exact.
* **modern** (the Unity game's default, menu "Gameplay"): the mobile release.

What modern changes, and where:

| Area | Original | Modern | Code |
|---|---|---|---|
| bend of an animation towards the stick | 22.5 deg (touch 36 / 0 / 18 deg x bonus), only if the stick is < 90 deg away, linear over the anim | 45 deg (touch 50 / 18 / 36 deg x bonus), stick up to 135 deg away, `frameBias^0.55` (felt earlier) | `HumanoidBase.CalculatePhysicsVector` |
| re-selecting the animation | every 20-80 ms near the ball, never > 10 m away; movement only within 12 m of the ball carrier | every 20 ms anywhere | `Humanoid.Process`, `Humanoid.SelectAnim` |
| re-selection limits | 22 frames between re-selections, 6 frames before the end, 1.5 m/s command change, never the same direction class | 8 frames, 3 frames, 0.9 m/s, the same class when it bends clearly closer to the stick | `Humanoid.SelectAnim` |
| automatic run to the ball | up to 100% (the closest player runs to the ball whatever the stick says) | at most 10% while the stick is pushed; with the stick released he still meets the ball (auto receive); not limited while pressing or with a pass / shot queued | `PlayerController.MovementAutoBiasCap`, `HumanController` |
| stick | normalized direction, dead zone 0.75 | analog: dead zone 0.18, below 55% deflection dribble pace | `HumanController._GetHidInput` |
| aiming a pass / shot released just after the stick | the player's direction | the stick's direction of the last 180 ms | `HumanController.AimDirection` |
| pass / shot assistance | short pass 40% direction / 70% power (a team mate nearby raises direction help up to ~80%), through 20/70, lob 20/50, shot 20% | 10% each, also capped after the proximity bonus (shot 8%) | `HumanController`, `AIfunctions.AI_GetPass` |
| top speed | 7.2-8.0 m/s (26-29 km/h) | `sprintVelocity * (0.86 + 0.3 * physical_velocity)`: 6.9-9.3 m/s (25-33 km/h); with the default database 30-32 km/h, median 31.7 | `PlayerBase.GetVelocityMultiplier` |
| body mass | - | `23.5 * height^2` (68-87 kg for 1.70-1.92 m): acceleration `(75 / mass)^0.3`, shoulder duels and trips | `GameplayProfile`, `HumanoidBase`, `Match` collisions |

Keyboards keep the original full auto direction for shots and passes (eight digital directions cannot aim); the
mobile game uses the analog touch stick.

Measured by `tests/Core.Tests/ModernControlTests.cs` (random stick directions, 1.2 s each, in a live match):

| | classic | modern (run) | modern (sprint) |
|---|---|---|---|
| time until running within 20 deg of the stick, median | 590 ms | 320 ms | 320 ms |
| same, turns < 60 deg | 230 ms | 110 ms | 150 ms |
| same, slowest 10% | 1180 ms | 560 ms | 1000 ms |
| direction error after 0.8 s, median / p90 | 3.6 / 55.7 deg | 0.1 / 7.0 deg | 0.2 / 13.7 deg |
| pass pulled towards a team mate, max | 81% | 10% | |
