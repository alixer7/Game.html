using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Attrition.EditorTools
{
    /// <summary>
    /// Command line build: Unity -batchmode -quit -projectPath . -executeMethod Attrition.EditorTools.AndroidBuild.Build
    /// Produces Builds/Android/Attrition.apk (development build with profiler connection when -development is passed).
    /// </summary>
    public static class AndroidBuild
    {
        [MenuItem("Attrition/Build Android APK", priority = 50)]
        public static void Build()
        {
            ProjectConfigurator.Configure();
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) scenes = new[] { BattlefieldBuilder.ScenePath };
            bool dev = System.Environment.GetCommandLineArgs().Contains("-development");
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = "Builds/Android/Attrition.apk",
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = dev ? BuildOptions.Development | BuildOptions.ConnectWithProfiler : BuildOptions.None,
            };
            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"Android build: {report.summary.result}, {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalTime}");
            if (Application.isBatchMode && report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }
    }
}
