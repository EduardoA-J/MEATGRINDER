using System;
using System.IO;
using Meatgrinder.Combat;
using Meatgrinder.Pickups;
using Meatgrinder.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Meatgrinder.Editor
{
    // Adds one contestable hazard per map without rebuilding scenes or their geometry.
    public static class BarrelMapInstaller
    {
        const string Root = "Assets/_Project/";
        const string PrefabPath = Root + "03_Prefabs/Environment/ExplosiveBarrel.prefab";
        static readonly string[] Scenes = { "M01/M01_TheSlaughterhouse", "M02/M02_CastleOfTheDamned", "M03/M03_RuinsOfTheForgotten", "M04/M04_TheLongestVoid" };
        static readonly Vector3[] Positions = { new Vector3(12, 0, 54), new Vector3(20, 0, -16), new Vector3(22, 0, -5), new Vector3(-44, 3, 2) };

        [MenuItem("Meatgrinder/Maps/Install explosive barrels")]
        public static void Install()
        {
            var prefab = CreatePrefab();
            for (int i = 0; i < Scenes.Length; i++)
            {
                var scene = EditorSceneManager.OpenScene(Root + "00_Scenes/Maps/" + Scenes[i] + ".unity", OpenSceneMode.Single);
                Physics.SyncTransforms();
                var root = GameObject.Find("ProductContent");
                if (root == null) throw new InvalidOperationException(scene.name + ": ProductContent missing");
                var group = root.transform.Find("ExplosiveBarrels");
                if (group != null && group.Find("ContestBarrel") != null) continue;
                Vector3 position = Positions[i];
                if (!Physics.Raycast(position + Vector3.up, Vector3.down, out var floor, 1.5f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < .75f)
                    throw new InvalidOperationException(scene.name + ": unsupported barrel position");
                position.y = floor.point.y;
                foreach (var marker in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                    if ((marker.name.StartsWith("Spawn_Human_") || marker.name.StartsWith("Spawn_Monster_")) &&
                        Vector3.Distance(position, marker.position) < 8f)
                        throw new InvalidOperationException(scene.name + ": barrel too close to " + marker.name);
                foreach (var pickup in UnityEngine.Object.FindObjectsByType<PickupController>(FindObjectsSortMode.None))
                    if (Vector3.Distance(position, pickup.transform.position) < 4f)
                        throw new InvalidOperationException(scene.name + ": barrel too close to " + pickup.name);
                if (Physics.CheckCapsule(position + Vector3.up * .36f, position + Vector3.up * .64f, .33f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    throw new InvalidOperationException(scene.name + ": barrel position is obstructed");
                if (group == null)
                {
                    var container = new GameObject("ExplosiveBarrels");
                    container.transform.SetParent(root.transform, false);
                    group = container.transform;
                }
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                instance.name = "ContestBarrel";
                instance.transform.SetParent(group, false);
                instance.transform.position = position;
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + scene.name);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[Maps] Contest barrels installed; balance and live multiplayer validation remain pending.");
        }

        static GameObject CreatePrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existing != null) return existing;
            var health = AssetDatabase.LoadAssetAtPath<HealthProfile>(Root + "02_ScriptableObjects/Resources/BarrelHealth.asset");
            var blast = AssetDatabase.LoadAssetAtPath<WeaponDefinition>(Root + "02_ScriptableObjects/Resources/BarrelBlast.asset");
            if (health == null || blast == null) throw new InvalidOperationException("Barrel configuration assets missing.");
            Directory.CreateDirectory(Root + "03_Prefabs/Environment");
            string matPath = Root + "05_ArtModels/Materials/Presentation/ExplosiveBarrel.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (material == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) throw new InvalidOperationException("URP Lit shader missing");
                material = new Material(shader) { color = new Color(.65f, .07f, .025f) };
                AssetDatabase.CreateAsset(material, matPath);
            }
            var root = new GameObject("ExplosiveBarrel");
            var collider = root.AddComponent<CapsuleCollider>();
            collider.center = new Vector3(0, .5f, 0); collider.height = 1f; collider.radius = .35f;
            var hazard = root.AddComponent<ExplosiveBarrel>();
            var healthData = new SerializedObject(root.GetComponent<HealthComponent>());
            healthData.FindProperty("profile").objectReferenceValue = health;
            healthData.ApplyModifiedPropertiesWithoutUndo();
            var hazardData = new SerializedObject(hazard);
            hazardData.FindProperty("blast").objectReferenceValue = blast;
            hazardData.ApplyModifiedPropertiesWithoutUndo();
            var cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cylinder.name = "RedTank"; cylinder.transform.SetParent(root.transform, false);
            cylinder.transform.localPosition = Vector3.up * .5f;
            cylinder.transform.localScale = new Vector3(.7f, .5f, .7f);
            UnityEngine.Object.DestroyImmediate(cylinder.GetComponent<Collider>());
            cylinder.GetComponent<Renderer>().sharedMaterial = material;
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            if (prefab == null) throw new InvalidOperationException("Could not save barrel prefab.");
            return prefab;
        }
    }
}
