#!/usr/bin/env bash
# Downloads UnityEngine 2021.3 reference assemblies (NuGet: UnityEngine.Modules) for the compile check.
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p .unityrefs
curl -sSL -o .unityrefs/um.nupkg https://api.nuget.org/v3-flatcontainer/unityengine.modules/2021.3.33/unityengine.modules.2021.3.33.nupkg
unzip -q -o .unityrefs/um.nupkg -d .unityrefs
echo "Unity reference assemblies in Tools/.unityrefs/lib/netstandard2.0"
# UnityEditor.dll for the editor-tools compile check (NuGet "Unity3D.SDK" 2021.1, reference only)
mkdir -p .unityrefs/editor
curl -sSL -o .unityrefs/sdk.nupkg https://api.nuget.org/v3-flatcontainer/unity3d.sdk/2021.1.14.1/unity3d.sdk.2021.1.14.1.nupkg
unzip -q -o -j .unityrefs/sdk.nupkg lib/UnityEditor.dll -d .unityrefs/editor
echo "UnityEditor reference in Tools/.unityrefs/editor"
