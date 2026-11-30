using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Meatgrinder.Presentation
{
    // Cosmetic only: no colliders, authority, random gameplay state or changes to routes.
    [ExecuteAlways]
    public sealed class MapAtmosphere : MonoBehaviour
    {
        public MapAtmosphereProfile Profile;
        public Renderer[] Mist = System.Array.Empty<Renderer>();
        bool savedFog;
        FogMode savedMode;
        Color savedColor;
        float savedDensity;

        void OnEnable()
        {
            savedFog = RenderSettings.fog; savedMode = RenderSettings.fogMode;
            savedColor = RenderSettings.fogColor; savedDensity = RenderSettings.fogDensity;
            RenderPipelineManager.beginCameraRendering += RenderCamera;
        }
        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= RenderCamera;
            RenderSettings.fog = savedFog; RenderSettings.fogMode = savedMode;
            RenderSettings.fogColor = savedColor; RenderSettings.fogDensity = savedDensity;
        }
        void RenderCamera(ScriptableRenderContext context, Camera camera)
        {
            if (Profile == null || camera.cameraType == CameraType.Preview || camera.targetTexture != null) return;
            // Persistent online cameras live outside the arena scene. No Camera.main dependency.
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            float height = Mathf.InverseLerp(0, Profile.HeightBlend, camera.transform.position.y);
            RenderSettings.fogColor = Color.Lerp(Profile.FogColor, Profile.HeightColor, height);
            RenderSettings.fogDensity = Profile.FogDensity * (1 + Profile.DensityVariation *
                Mathf.Sin(Time.realtimeSinceStartup * Mathf.PI * 2 / Mathf.Max(1, Profile.WeatherPeriod)));
            if (camera.cameraType == CameraType.Game)
            {
                var data = camera.GetUniversalAdditionalCameraData();
                data.requiresDepthTexture = true;
                data.renderPostProcessing = true;
            }
            foreach (var mist in Mist)
                if (mist != null) mist.enabled = Profile.VolumetricMist;
        }
    }
}
