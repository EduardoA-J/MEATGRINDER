using UnityEngine;

namespace Meatgrinder.Presentation
{
    // Isolated presentation camera. The preview never carries gameplay or colliders.
    public sealed class CharacterPreview : MonoBehaviour
    {
        GameObject stage, model, shownPrefab;
        Camera camera;
        RenderTexture texture;
        public void Initialize(UnityEngine.UI.RawImage target)
        {
            stage = new GameObject("CharacterPreviewStage");
            stage.transform.position = new Vector3(10000, 10000, 10000);
            var cameraObject = new GameObject("PreviewCamera", typeof(Camera));
            cameraObject.transform.SetParent(stage.transform, false);
            cameraObject.transform.localPosition = new Vector3(0, 1.05f, 3.2f);
            cameraObject.transform.LookAt(stage.transform.position + Vector3.up * .95f);
            camera = cameraObject.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = GameUi.Ink;
            camera.fieldOfView = 40;
            camera.nearClipPlane = .05f;
            camera.farClipPlane = 8;
            camera.cullingMask = 1 << 31;
            var light = new GameObject("PreviewLight", typeof(Light)).GetComponent<Light>();
            light.transform.SetParent(stage.transform, false);
            light.transform.localPosition = new Vector3(0, 2, 2);
            light.type = LightType.Point; light.range = 8; light.intensity = 3;
            light.cullingMask = 1 << 31;
            texture = new RenderTexture(384, 384, 16) { name = "CharacterPreview" };
            texture.Create(); camera.targetTexture = texture;
            target.texture = texture;
            target.raycastTarget = false;
            stage.SetActive(false);
        }
        public void Show(GameObject prefab, bool visible)
        {
            if (stage == null) return;
            stage.SetActive(visible && prefab != null);
            if (!visible || prefab == shownPrefab) return;
            if (model != null) Destroy(model);
            shownPrefab = prefab;
            if (prefab == null) return;
            model = Instantiate(prefab, stage.transform, false);
            foreach (var child in model.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 31;
            foreach (var collider in model.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var behaviour in model.GetComponentsInChildren<MonoBehaviour>(true)) behaviour.enabled = false;
            foreach (var view in model.GetComponentsInChildren<Camera>(true)) view.enabled = false;
            foreach (var listener in model.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
            var animator = model.GetComponentInChildren<Animator>();
            if (animator != null) { animator.SetBool("Alive", true); animator.SetBool("Grounded", true); }
        }
        void Update() { if (model != null) model.transform.localRotation = Quaternion.Euler(0, 15 + Mathf.Sin(Time.unscaledTime * .4f) * 15, 0); }
        void OnDestroy()
        {
            if (stage != null) Destroy(stage);
            if (texture != null) { texture.Release(); Destroy(texture); }
        }
    }
}
