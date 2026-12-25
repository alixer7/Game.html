using System.Globalization;
using System.IO;
using System.Text;
using Overcrest.Core;

namespace Overcrest.Lab.UnityProject
{
    /// <summary>
    /// The one scene of the game: a camera, the sun and the stage. Everything else is built by the stage, so the scene file
    /// stays small and never has to be edited by hand. The camera stands where a race on the first track begins.
    /// </summary>
    internal static class SceneFile
    {
        public const string Path = "Assets/Overcrest/Scenes/Overcrest.unity";

        // Scripts of the render pipeline that extend cameras and lights.
        private const string CameraData = "a79441f348de89743a2939f4d699eac1", LightData = "474bcb49853aa07438625e644c072ee6";

        private const long CameraObject = 100000, SunObject = 200000, StageObject = 300000;

        public static string Text()
        {
            Pose eye = StartOfFirstTrack(out double fieldOfView, out V3 sun);
            var text = new StringBuilder("%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n");
            Settings(text);

            Object(text, CameraObject, "Main Camera", "MainCamera", eye.p, eye.q, 1, 2, 3, 4);
            Component(text, 20, "Camera", CameraObject + 2, CameraObject);
            text.Append("  serializedVersion: 2\n  m_ClearFlags: 2\n  m_BackGroundColor: {r: 0.04, g: 0.06, b: 0.09, a: 1}\n  m_projectionMatrixMode: 1\n  m_GateFitMode: 2\n  m_FOVAxisMode: 0\n");
            text.Append("  m_SensorSize: {x: 36, y: 24}\n  m_LensShift: {x: 0, y: 0}\n  m_FocalLength: 50\n");
            text.Append("  m_NormalizedViewPortRect:\n    serializedVersion: 2\n    x: 0\n    y: 0\n    width: 1\n    height: 1\n");
            text.Append("  near clip plane: 0.1\n  far clip plane: 6000\n  field of view: ").Append(Number(fieldOfView)).Append("\n  orthographic: 0\n  orthographic size: 5\n  m_Depth: -1\n");
            text.Append("  m_CullingMask:\n    serializedVersion: 2\n    m_Bits: 4294967295\n  m_RenderingPath: -1\n  m_TargetTexture: {fileID: 0}\n  m_TargetDisplay: 0\n  m_TargetEye: 3\n");
            text.Append("  m_HDR: 1\n  m_AllowMSAA: 1\n  m_AllowDynamicResolution: 0\n  m_ForceIntoRT: 0\n  m_OcclusionCulling: 0\n  m_StereoConvergence: 10\n  m_StereoSeparation: 0.022\n");
            Component(text, 81, "AudioListener", CameraObject + 3, CameraObject);
            Script(text, CameraObject + 4, CameraObject, CameraData);
            text.Append("  m_RenderShadows: 1\n  m_RequiresDepthTextureOption: 2\n  m_RequiresOpaqueTextureOption: 2\n  m_CameraType: 0\n  m_Cameras: []\n  m_RendererIndex: -1\n");
            text.Append("  m_VolumeLayerMask:\n    serializedVersion: 2\n    m_Bits: 1\n  m_VolumeTrigger: {fileID: 0}\n  m_VolumeFrameworkUpdateModeOption: 2\n  m_RenderPostProcessing: 1\n");
            text.Append("  m_Antialiasing: 0\n  m_AntialiasingQuality: 2\n  m_StopNaN: 0\n  m_Dithering: 0\n  m_ClearDepth: 1\n  m_AllowXRRendering: 0\n  m_AllowHDROutput: 0\n  m_Version: 2\n");

            Qd towards = Qd.Look(new V3(-sun.x, -sun.y, -sun.z), new V3(0, 1, 0));
            Object(text, SunObject, "Sun", "Untagged", new V3(0, 0, 0), towards, 1, 2, 3);
            Component(text, 108, "Light", SunObject + 2, SunObject);
            text.Append("  serializedVersion: 11\n  m_Type: 1\n  m_Color: {r: 1, g: 0.94, b: 0.84, a: 1}\n  m_Intensity: 2\n  m_Range: 10\n  m_SpotAngle: 30\n  m_InnerSpotAngle: 21.80208\n  m_CookieSize: 10\n");
            text.Append("  m_Shadows:\n    m_Type: 2\n    m_Resolution: -1\n    m_CustomResolution: -1\n    m_Strength: 1\n    m_Bias: 0.05\n    m_NormalBias: 0.4\n    m_NearPlane: 0.2\n");
            text.Append("  m_Cookie: {fileID: 0}\n  m_DrawHalo: 0\n  m_Flare: {fileID: 0}\n  m_RenderMode: 0\n  m_CullingMask:\n    serializedVersion: 2\n    m_Bits: 4294967295\n  m_RenderingLayerMask: 1\n");
            text.Append("  m_Lightmapping: 4\n  m_LightShadowCasterMode: 0\n  m_AreaSize: {x: 1, y: 1}\n  m_BounceIntensity: 1\n  m_ColorTemperature: 6570\n  m_UseColorTemperature: 0\n");
            Script(text, SunObject + 3, SunObject, LightData);
            text.Append("  m_Version: 3\n  m_UsePipelineSettings: 1\n  m_AdditionalLightsShadowResolutionTier: 2\n");

            Object(text, StageObject, "Stage", "Untagged", new V3(0, 0, 0), Qd.Identity, 1, 2);
            Script(text, StageObject + 2, StageObject, UnityFiles.Guid("Assets/Overcrest/Runtime/Stage.cs"));
            text.Append("  _camera: {fileID: ").Append(CameraObject + 2).Append("}\n  _sun: {fileID: ").Append(SunObject + 2).Append("}\n  _previewTrack: ").Append(Campaign.Tracks[0].Id).Append('\n');

            text.Append("--- !u!1660057539 &9223372036854775807\nSceneRoots:\n  m_ObjectHideFlags: 0\n  m_Roots:\n");
            foreach (long root in new[] { CameraObject, SunObject, StageObject }) text.Append("  - {fileID: ").Append(root + 1).Append("}\n");
            return text.ToString();
        }

        private static Pose StartOfFirstTrack(out double fieldOfView, out V3 sun)
        {
            var app = new App(new LabHost(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "overcrest-scene"))) { Threads = false };
            var input = new InputFrame { PixelW = 1920, PixelH = 1080, Safe = new Box(0, 0, 1920, 1080) };
            app.Select(Campaign.Tracks[0].Id);
            app.Frame(0, input);
            app.Adopt();
            app.Go(Page.Race);
            app.Frame(0, input);
            fieldOfView = app.Fov;
            sun = app.Track.Theme.Env.SunDir;
            return app.Camera;
        }

        /// <summary>Scene settings that every scene file begins with. The game brings its own sky and light, so they are empty.</summary>
        private static void Settings(StringBuilder text)
        {
            text.Append("--- !u!29 &1\nOcclusionCullingSettings:\n  m_ObjectHideFlags: 0\n  serializedVersion: 2\n  m_OcclusionBakeSettings:\n    smallestOccluder: 5\n    smallestHole: 0.25\n    backfaceThreshold: 100\n");
            text.Append("  m_SceneGUID: 00000000000000000000000000000000\n  m_OcclusionCullingData: {fileID: 0}\n");
            text.Append("--- !u!104 &2\nRenderSettings:\n  m_ObjectHideFlags: 0\n  serializedVersion: 10\n  m_Fog: 0\n  m_FogColor: {r: 0.5, g: 0.5, b: 0.5, a: 1}\n  m_FogMode: 3\n  m_FogDensity: 0.01\n  m_LinearFogStart: 0\n  m_LinearFogEnd: 300\n");
            text.Append("  m_AmbientSkyColor: {r: 0.35, g: 0.45, b: 0.6, a: 1}\n  m_AmbientEquatorColor: {r: 0.35, g: 0.4, b: 0.45, a: 1}\n  m_AmbientGroundColor: {r: 0.2, g: 0.2, b: 0.2, a: 1}\n  m_AmbientIntensity: 1\n  m_AmbientMode: 3\n");
            text.Append("  m_SubtractiveShadowColor: {r: 0.42, g: 0.478, b: 0.627, a: 1}\n  m_SkyboxMaterial: {fileID: 0}\n  m_HaloStrength: 0.5\n  m_FlareStrength: 1\n  m_FlareFadeSpeed: 3\n  m_HaloTexture: {fileID: 0}\n");
            text.Append("  m_SpotCookie: {fileID: 10001, guid: 0000000000000000e000000000000000, type: 0}\n  m_DefaultReflectionMode: 1\n  m_DefaultReflectionResolution: 128\n  m_ReflectionBounces: 1\n  m_ReflectionIntensity: 1\n");
            text.Append("  m_CustomReflection: {fileID: 0}\n  m_Sun: {fileID: ").Append(SunObject + 2).Append("}\n  m_UseRadianceAmbientProbe: 0\n");
            text.Append("--- !u!157 &3\nLightmapSettings:\n  m_ObjectHideFlags: 0\n  serializedVersion: 12\n  m_GIWorkflowMode: 1\n  m_GISettings:\n    serializedVersion: 2\n    m_BounceScale: 1\n    m_IndirectOutputScale: 1\n    m_AlbedoBoost: 1\n");
            text.Append("    m_EnvironmentLightingMode: 0\n    m_EnableBakedLightmaps: 0\n    m_EnableRealtimeLightmaps: 0\n  m_LightingDataAsset: {fileID: 0}\n  m_LightingSettings: {fileID: 0}\n");
            text.Append("--- !u!196 &4\nNavMeshSettings:\n  serializedVersion: 2\n  m_ObjectHideFlags: 0\n  m_BuildSettings:\n    serializedVersion: 3\n    agentTypeID: 0\n    agentRadius: 0.5\n    agentHeight: 2\n    agentSlope: 45\n    agentClimb: 0.4\n");
            text.Append("    ledgeDropHeight: 0\n    maxJumpAcrossDistance: 0\n    minRegionArea: 2\n    manualCellSize: 0\n    cellSize: 0.16666667\n    manualTileSize: 0\n    tileSize: 256\n    buildHeightMesh: 0\n    maxJobWorkers: 0\n    preserveTilesOutsideBounds: 0\n");
            text.Append("    debug:\n      m_Flags: 0\n  m_NavMeshData: {fileID: 0}\n");
        }

        private static void Object(StringBuilder text, long id, string name, string tag, V3 position, Qd rotation, params int[] components)
        {
            text.Append("--- !u!1 &").Append(id).Append("\nGameObject:\n");
            Origin(text);
            text.Append("  serializedVersion: 6\n  m_Component:\n");
            foreach (int component in components) text.Append("  - component: {fileID: ").Append(id + component).Append("}\n");
            text.Append("  m_Layer: 0\n  m_Name: ").Append(name).Append("\n  m_TagString: ").Append(tag).Append("\n  m_Icon: {fileID: 0}\n  m_NavMeshLayer: 0\n  m_StaticEditorFlags: 0\n  m_IsActive: 1\n");

            text.Append("--- !u!4 &").Append(id + 1).Append("\nTransform:\n");
            Origin(text);
            text.Append("  m_GameObject: {fileID: ").Append(id).Append("}\n  serializedVersion: 2\n");
            text.Append("  m_LocalRotation: {x: ").Append(Number(rotation.x)).Append(", y: ").Append(Number(rotation.y)).Append(", z: ").Append(Number(rotation.z)).Append(", w: ").Append(Number(rotation.w)).Append("}\n");
            text.Append("  m_LocalPosition: {x: ").Append(Number(position.x)).Append(", y: ").Append(Number(position.y)).Append(", z: ").Append(Number(position.z)).Append("}\n");
            text.Append("  m_LocalScale: {x: 1, y: 1, z: 1}\n  m_ConstrainProportionsScale: 0\n  m_Children: []\n  m_Father: {fileID: 0}\n  m_LocalEulerAnglesHint: {x: 0, y: 0, z: 0}\n");
        }

        private static void Component(StringBuilder text, int type, string name, long id, long owner)
        {
            text.Append("--- !u!").Append(type).Append(" &").Append(id).Append('\n').Append(name).Append(":\n");
            Origin(text);
            text.Append("  m_GameObject: {fileID: ").Append(owner).Append("}\n  m_Enabled: 1\n");
        }

        private static void Script(StringBuilder text, long id, long owner, string script)
        {
            Component(text, 114, "MonoBehaviour", id, owner);
            text.Append("  m_EditorHideFlags: 0\n  m_Script: {fileID: 11500000, guid: ").Append(script).Append(", type: 3}\n  m_Name: \n  m_EditorClassIdentifier: \n");
        }

        private static void Origin(StringBuilder text)
        {
            text.Append("  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n");
        }

        private static string Number(double value)
        {
            return value.ToString("0.#######", CultureInfo.InvariantCulture);
        }
    }
}
