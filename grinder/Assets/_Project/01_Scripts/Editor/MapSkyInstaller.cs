using System;
using System.IO;
using Meatgrinder.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Meatgrinder.Editor
{
    public static class MapSkyInstaller
    {
        const string Root = "Assets/_Project/";
        static readonly string[] Files = { "map2.exr", "map3.hdr", "map4.exr" };
        static readonly int[] Maps = { 2, 3, 4 };
        static readonly float[] Orientations = { 0f, 0f, 0f }; // PENDIENTE: visual review

        [MenuItem("Meatgrinder/Art/Install numbered HDRI skies and M02 rain")]
        public static void Install()
        {
            string skyRoot = Root + "05_ArtModels/Environment/SkyBoxes/";
            string materialRoot = skyRoot + "Materials/";
            Directory.CreateDirectory(materialRoot);
            var shader = Shader.Find("MEATGRINDER/HDRI Weather Sky");
            if (shader == null) throw new InvalidOperationException("HDRI sky shader missing");
            for (int i = 0; i < Maps.Length; i++)
            {
                string source = skyRoot + Files[i];
                var importer = AssetImporter.GetAtPath(source) as TextureImporter;
                if (importer == null) throw new InvalidOperationException("HDRI missing: " + source);
                importer.textureShape = TextureImporterShape.Texture2D;
                importer.sRGBTexture = false;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = true;
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.SaveAndReimport();
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(source);
                if (texture == null) throw new InvalidOperationException("HDRI import failed: " + source);
                string materialPath = materialRoot + "M0" + Maps[i] + "_HDRI.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if (material == null)
                {
                    material = new Material(shader);
                    AssetDatabase.CreateAsset(material, materialPath);
                }
                material.shader = shader;
                material.SetTexture("_MainTex", texture);
                material.SetFloat("_Exposure", 1f);
                material.SetFloat("_FlipVertical", Maps[i] == 2 ? 1f : 0f);
                material.SetFloat("_Rotation", Orientations[i]);
                material.SetFloat("_RotationSpeed", 1000f);
                material.SetFloat("_Distortion", .003f);
                EditorUtility.SetDirty(material);
                string scenePath = Root + "00_Scenes/Maps/M0" + Maps[i] + "/" + ProductSceneInstaller.MapNames[Maps[i] - 1] + ".unity";
                var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                RenderSettings.skybox = material;
                var group = GameObject.Find("HDRIWeather");
                if (group == null) group = new GameObject("HDRIWeather");
                var weather = group.GetComponent<MapSkyAndRain>();
                if (weather == null) weather = group.AddComponent<MapSkyAndRain>();
                ParticleSystem rain = Maps[i] == 2 ? InstallRain(group.transform) : null;
                weather.Configure(material, rain, Orientations[i], 1000f, .003f);
                EditorUtility.SetDirty(weather);
                foreach (var camera in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    camera.clearFlags = CameraClearFlags.Skybox;
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + scene.name);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[HDRI] Installed M02-M04 skies and M02 cosmetic rain.");
        }

        static ParticleSystem InstallRain(Transform parent)
        {
            var existing = parent.Find("Rain");
            var rainObject = existing != null ? existing.gameObject : new GameObject("Rain", typeof(ParticleSystem));
            rainObject.transform.SetParent(parent, false);
            var rain = rainObject.GetComponent<ParticleSystem>();
            var main = rain.main;
            main.loop = true;
            main.startLifetime = 3.2f;
            main.prewarm = true;
            main.startSpeed = 25f;
            main.startSize = .012f;
            main.maxParticles = 20000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(.64f, .76f, .85f, .62f);
            var emission = rain.emission;
            emission.rateOverTime = 5500f;
            var shape = rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            // The emitter faces down: local XY spans world XZ.
            shape.scale = new Vector3(600f, 560f, .2f);
            rainObject.transform.position = new Vector3(0f, 60f, 0f);
            rainObject.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var renderer = rain.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 3f;
            renderer.velocityScale = .008f;
            var rainShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (rainShader != null)
            {
                string path = Root + "05_ArtModels/Environment/SkyBoxes/Materials/M02_Rain.mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null) { material = new Material(rainShader); AssetDatabase.CreateAsset(material, path); }
                renderer.sharedMaterial = material;
            }
            return rain;
        }
    }
}
