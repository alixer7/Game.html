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
| `phone … cost:SECONDS` | what a frame costs the processor: game, scene, sound |
| `load [track…]` | how long a track takes to build, step by step, its memory, and a checksum of the finished world |
| `monkey SECONDS SEED` | plays the phone player at random: taps, drags, many fingers, back key, leaving the app, hitches, new starts; on a failure it prints the last events |
| `phone … scan:SECONDS` | drives on and searches the unfinished picture for impossible values (not a number, infinite, negative), then names the object that drew them |

`python3 Tools/Lab/sparkle.py picture...` counts single pixels that are much brighter than everything around them, and says where
they gather. Such dots flicker while driving: usually a bright line or surf that has become thinner than a pixel.

`Tools/Unity/ApiCheck` compiles the Unity scripts against Unity's published assemblies, for the editor, Android and iOS.
`Tools/Unity/check_files.py` compares the generated settings with files written by Unity itself.

## The runtime of phones

The Android player runs on Mono, which is several times slower than the desktop runtime. To measure with it on a computer:

    dotnet publish -c Release -r linux-x64 --self-contained -p:UseMonoRuntime=true -o bin/Mono/net8.0
    bin/Mono/net8.0/lab load
    bin/Mono/net8.0/lab phone out.png 320x144 1 track:crown go bot wait:4 cost:20

The checksums of `load` must be the same on both runtimes: every phone has to build exactly the same track.
