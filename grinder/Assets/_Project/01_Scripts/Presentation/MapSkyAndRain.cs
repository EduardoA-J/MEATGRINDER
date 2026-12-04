using UnityEngine;
using UnityEngine.Rendering;

namespace Meatgrinder.Presentation
{
    // Cosmetic weather. Never changes movement, damage or network state.
    public sealed class MapSkyAndRain : MonoBehaviour
    {
        [SerializeField] Material skyMaterial;
        [SerializeField] ParticleSystem rain;
        [SerializeField] float orientation;
        [SerializeField] float rotationSpeed = 1000f;
        [SerializeField] float distortion = .003f;
        Material activeSky;
        Material previousSky;

        public void Configure(Material material, ParticleSystem particles, float degrees, float speed, float warp)
        {
            skyMaterial = material; rain = particles; orientation = degrees;
            rotationSpeed = speed; distortion = warp;
        }

        void OnEnable()
        {
            if (skyMaterial == null) return;
            previousSky = RenderSettings.skybox;
            activeSky = new Material(skyMaterial);
            activeSky.SetFloat("_Rotation", orientation);
            activeSky.SetFloat("_RotationSpeed", rotationSpeed);
            activeSky.SetFloat("_Distortion", distortion);
            RenderSettings.skybox = activeSky;
            RenderPipelineManager.beginCameraRendering += ApplyCamera;
        }

        void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= ApplyCamera;
            if (RenderSettings.skybox == activeSky) RenderSettings.skybox = previousSky;
            if (activeSky != null) Destroy(activeSky);
        }

        void ApplyCamera(ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType == CameraType.Game && camera.targetTexture == null)
                camera.clearFlags = CameraClearFlags.Skybox;
        }

        void LateUpdate()
        {
            if (rain == null) return;
            Camera[] cameras = Camera.allCameras;
            for (int i = 0; i < cameras.Length; i++)
            {
                var camera = cameras[i];
                if (camera.cameraType != CameraType.Game || !camera.enabled) continue;
                Vector3 point = camera.transform.position;
                rain.transform.position = new Vector3(point.x, point.y + 18f, point.z);
                return;
            }
        }
    }
}
