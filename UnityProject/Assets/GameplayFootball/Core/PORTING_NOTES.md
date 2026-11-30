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
