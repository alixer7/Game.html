# Overcrest

An arcade time-trial racing game for phones, made with Unity. Twenty-four hand-built tracks, most of them
in large stadiums whose hills, squares, roofs and lakes are part of the way, one very quick car, and a clock that counts thousandths. Easy to drive, hard to drive fast.

## Open it in Unity

1. Install **Unity 6000.0 LTS** (made for 6000.0.23f1, any later 6000.0 version will do) with *Android Build Support*.
2. In Unity Hub choose *Add project from disk* and pick this folder. The first import takes a few minutes.
3. The scene `Assets/Overcrest/Scenes/Overcrest.unity` opens by itself and shows the first track.
4. Press **Play**.

To build for a phone: *File > Build Profiles > Android > Switch Platform*, then *Build and Run*. Everything else is set up.

## Controls

| | Touch | Keyboard | Gamepad |
|---|---|---|---|
| Steer | slide the left thumb sideways | A / D or arrows | left stick |
| Accelerate | by itself (can be switched off) | W or up | right trigger or A |
| Brake, start a drift | right thumb | S, down or space | left trigger or X |
| Back to the last checkpoint | flag button | Enter | B |
| Restart | round arrow | R or Delete | Y |
| Camera | in the settings | C | in the settings |
| Pause | pause button or the back gesture | Escape | Start |

Steering can also be two buttons or tilting the phone, and sensitivity, button size and side can be changed in the settings.

## Where things are

| Folder | What it holds |
|---|---|
| `Assets/Overcrest/Core` | the game itself in plain C#: physics, tracks, scenery, rules, menus. It does not know Unity. |
| `Assets/Overcrest/Runtime` | the thin layer that shows the core in Unity: meshes, materials, light, sound, touch |
| `Assets/Overcrest/Editor` | shows the track in the scene while the game is not running, small safety checks |
| `Assets/Overcrest/Resources` | textures, shaders, sounds, medal ghosts |
| `Tools/Lab` | the test bench: runs, measures and renders the game without Unity |
| `Tools/Phone` | a small Android player for quick trials without Unity |
| `Tools/Assets` | scripts that made textures, signs, font and icons |
| `Docs` | objectives, status, decisions, track design, driving model, licences |

Start with [Docs/Status.md](Docs/Status.md) to see what is done and what comes next.
