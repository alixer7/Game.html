using UnityEngine;
using UnityEngine.Rendering.Universal;
using Pose = Overcrest.Core.Pose;

namespace Overcrest
{
    /// <summary>The camera and the sun. Both normally come from the scene; whatever is missing is created.</summary>
    internal sealed class Rig
    {
        private const float Near = 0.25f, Far = 6000;

        private readonly float[] _ranges = new float[32];

        public Rig(Camera camera, Light sun, Transform parent, Bag bag)
        {
            Camera = camera != null ? camera : Camera.main;
            if (Camera == null) Camera = bag.Child("Camera", parent).AddComponent<Camera>();
            if (Object.FindAnyObjectByType<AudioListener>() == null) Camera.gameObject.AddComponent<AudioListener>();
            Prepare(Camera);

            Sun = sun != null ? sun : RenderSettings.sun;
            if (Sun == null) Sun = Object.FindAnyObjectByType<Light>();
            if (Sun == null) Sun = bag.Child("Sun", parent).AddComponent<Light>();
            RenderSettings.sun = Sun;
        }

        public Camera Camera { get; }
        public Light Sun { get; }

        /// <summary>Distance at which small features disappear.</summary>
        public float DetailRange
        {
            set
            {
                _ranges[TrackView.DetailLayer] = value;
                Camera.layerCullDistances = _ranges;
                Camera.layerCullSpherical = true;
            }
        }

        public void Aim(in Pose pose, double fieldOfView)
        {
            Camera.transform.Place(pose);
            Camera.fieldOfView = (float)fieldOfView;
        }

        private static void Prepare(Camera camera)
        {
            camera.orthographic = false;
            camera.nearClipPlane = Near;
            camera.farClipPlane = Far;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.allowHDR = true;
            camera.allowMSAA = true;
            camera.useOcclusionCulling = false;

            UniversalAdditionalCameraData settings = camera.GetUniversalAdditionalCameraData();
            settings.renderPostProcessing = true;
            settings.renderShadows = true;
            settings.dithering = true;
            settings.antialiasing = AntialiasingMode.None;
            settings.requiresColorOption = CameraOverrideOption.Off;
            settings.requiresDepthOption = CameraOverrideOption.Off;
            settings.volumeLayerMask = 1;
        }
    }
}
