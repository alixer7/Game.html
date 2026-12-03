# Asset licences

Every third-party asset in this project is permissively licensed. Everything
that is not listed here (the code, the stadium, pitch, crowd and LED boards, the
shaders, all audio and the app icon) was made for this project.

| Asset | Where it is used | Source | Licence |
|---|---|---|---|
| Player bodies, heads, hair and textures (Sports_Male_02 / Sports_Male_03) | `assets/characters/footballer.glb`, `assets/characters/textures/` | [Microsoft Rocketbox Avatar Library](https://github.com/microsoft/Microsoft-Rocketbox) | MIT |
| Motion-captured locomotion, idle and cheering clips (`rb_*`, `lp_*`) | `assets/characters/football_anims.glb` | Microsoft Rocketbox Avatar Library | MIT |
| Football actions: passes, shots, volleys, headers, traps, ball control, tackles, slides, goalkeeper saves, throw-ins, falls, celebrations (`gf_*`), retargeted to the Rocketbox skeleton | `assets/characters/football_anims.glb` | Gameplay Football animation set, as distributed in [google-research/football](https://github.com/google-research/football) (`third_party/gfootball_engine`) | The Unlicense (public domain) |
| Cairo font (Arabic and Latin UI) | `assets/fonts/Cairo.ttf` | [Google Fonts](https://github.com/google/fonts) | SIL Open Font License 1.1 (`assets/fonts/OFL_Cairo.txt`) |
| Anton font (titles) | `assets/fonts/Anton.ttf` | Google Fonts | SIL Open Font License 1.1 (`assets/fonts/OFL_Anton.txt`) |
| Oswald font (numbers, Latin UI) | `assets/fonts/Oswald.ttf` | Google Fonts | SIL Open Font License 1.1 (`assets/fonts/OFL_Oswald.txt`) |
| Godot Engine 4.7 (runtime in the APK) | export templates | [godotengine/godot](https://github.com/godotengine/godot) | MIT |

## Made for this project

- **Audio** (`assets/audio/`): synthesised by `tools/audio/synth_sfx.py`. That
  covers the crowd ambience and its reactions (built from many synthetic voices),
  the kicks, the referee's whistle, the net and the woodwork.
- **Stadium**: the pitch shader, goals and nets, the two-tier bowl, the instanced
  crowd (procedural silhouettes), the roof and floodlights and the LED boards. The
  sponsors on the boards are fictional.
- **Teams and players**: fictional clubs, kits and generated names
  (`scripts/core/teams_db.gd`).
- **Character pipeline**: `tools/blender/build_characters.py` retargets the
  animations, extracts ball-contact metadata and builds the glTF files.
