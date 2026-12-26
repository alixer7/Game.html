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
| `check` | Is the simulation deterministic? Do walls, loops, slopes, restart and recovery behave? |
| `report <track>` | curvature, clearances, jumps, crossing roads |
| `best <seconds> <threads> [track]` | searches a faster line and stores it in `Lines/` |
| `crowd <track> [drivers]` | how beginners, average and good drivers get around, and where they lose it |
| `medals`, `ghosts` | records the medal ghosts, lists them |
| `game out.png 1600x720 2 track:first-light go bot wait:5 shot` | plays the real game loop with menus and HUD, takes pictures or films |
| `shot neon-tide -1 out.png 960x432 s:260` | a picture from any point of a track |
| `stage out.png 1200x540` | runs the Unity layer against a stand-in engine |
| `shaders <Graphics repository>/Packages` | compiles every shader variant with the real URP includes |
| `unity` | writes all .meta files, pipelines, scene and settings, and checks them |
| `audio` | synthesises all sounds and music |
| `phonepack`, `phone` | packs data for the phone player and runs it without a phone |
| `phonepack half <file>`, then `phone` with `OC_SHADERS=<file>` | shows the picture with the 16 bit arithmetic of phone chips |
| `phone … scan:SECONDS` | drives on and searches the unfinished picture for impossible values (not a number, infinite, negative), then names the object that drew them |

`Tools/Unity/ApiCheck` compiles the Unity scripts against Unity's published assemblies, for the editor, Android and iOS.
`Tools/Unity/check_files.py` compares the generated settings with files written by Unity itself.
