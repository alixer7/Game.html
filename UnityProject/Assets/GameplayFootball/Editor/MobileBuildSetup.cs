// Menu "Gameplay Football > Configure Android Phone Build": player settings for a phone release - landscape only,
// IL2CPP / ARM64 (required by Google Play, and faster), Android frame pacing (smooth 60 / 120 Hz), full screen with
// the picture under the camera hole (the user interface stays inside Screen.safeArea, see DeviceLayout).
// Identity settings (company, package name, icons, signing) are left to you.

using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace GameplayFootball.EditorTools
{
    public static class MobileBuildSetup
    {
        [MenuItem("Gameplay Football/Configure Android Phone Build")]
        public static void Configure()
        {
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;

            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.optimizedFramePacing = true;
            PlayerSettings.Android.startInFullscreen = true;
            PlayerSettings.Android.renderOutsideSafeArea = true;

            EditorUtility.DisplayDialog("Gameplay Football",
                "Android player settings: landscape, IL2CPP ARM64, optimized frame pacing, full screen.\n\n" +
                "Set your own company / package name, icon and signing in Project Settings > Player before publishing.", "OK");
            Debug.Log("Gameplay Football: Android phone build configured.");
        }
    }
}
