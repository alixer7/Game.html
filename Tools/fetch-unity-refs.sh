#!/usr/bin/env bash
# Downloads UnityEngine 2021.3 reference assemblies (NuGet: UnityEngine.Modules) for the compile check.
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p .unityrefs
curl -sSL -o .unityrefs/um.nupkg https://api.nuget.org/v3-flatcontainer/unityengine.modules/2021.3.33/unityengine.modules.2021.3.33.nupkg
unzip -q -o .unityrefs/um.nupkg -d .unityrefs
echo "Unity reference assemblies in Tools/.unityrefs/lib/netstandard2.0"
