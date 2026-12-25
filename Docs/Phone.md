# Phone player

`Tools/Phone` is a small Android app that plays the game without Unity, for quick trials on a real device. It contains the same
core as the Unity project: physics, tracks, rules, controls, menus, ghosts and records are the same code. The project's own
shaders are translated and drawn by a compact OpenGL ES 3.1 renderer that follows the render pipeline of the project.

It is a preview, not the product. The Unity build has softer shadows, uses Vulkan and will receive all later graphics work first.

- `Shared` holds renderer, texture loading, sound mixer and session. The lab compiles it too, so it is tested on a computer.
- `Android` holds the activity, touch, gamepad, tilt, sound output and storage.
- `Assets` is made by the tools and is not part of the repository.

## Build

```
pip install astc-encoder-py pillow numpy
python3 Tools/Assets/phone.py Assets/Overcrest/Resources Tools/Phone/Assets/tex
cd Tools/Lab && dotnet bin/Release/net8.0/lab.dll phonepack
cd ../Phone/Android && dotnet build -c Release -p:RuntimeIdentifiers=android-arm64
```

Needs the .NET 8 Android workload, an Android SDK with platform 34, and a signing key of your own.

If the app cannot start it shows the reason with a button to copy it. After the 1st, 10th, 100th... frame it writes a line with
the tag `Overcrest` to the system log. Built with `-p:Snapshots=true` it also saves a picture of itself every six seconds in
its external files folder, for test phones that cannot take screenshots.

## Shaders

The lab translates the project's HLSL with glslang, SPIRV-Tools and SPIRV-Cross. Two steps in between are our own:

- `Tools/Lab/Phone/Precision.cs` gives `half` the meaning it has in Unity's compiler. glslang alone would squeeze world
  positions into 16 bits whenever a direction made of them is stored in a `half`.
- Matrices are stored column by column and turned over in the shader, because phone drivers differ in how well they
  support the other layout.
