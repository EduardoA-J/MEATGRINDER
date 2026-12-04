using System;
using Meatgrinder.Pickups;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Meatgrinder.Editor
{
    // Installs real pickup controllers in the product scenes without rebuilding geometry.
    public static class ExpandedArsenalMapInstaller
    {
        struct Placement
        {
            public string Asset, Label;
            public Vector3 Position;
            public Placement(string asset, string label, float x, float y, float z)
            { Asset = asset; Label = label; Position = new Vector3(x, y, z); }
        }
        static readonly string[] Scenes = {
            "M01/M01_TheSlaughterhouse", "M02/M02_CastleOfTheDamned",
            "M03/M03_RuinsOfTheForgotten", "M04/M04_TheLongestVoid"
        };
        static readonly Placement[][] Layout = {
            new[] { new Placement("MachineGun", "MACHINE GUN", -50,.45f,2), new Placement("SuperShotgun", "SUPER SHOTGUN", 58,.45f,8), new Placement("LightningGun", "LIGHTNING GUN", 0,6.45f,70) },
            new[] { new Placement("MachineGun", "MACHINE GUN", -4,.45f,-62), new Placement("SuperShotgun", "SUPER SHOTGUN", 50,1.05f,10), new Placement("LightningGun", "LIGHTNING GUN", -4,12.45f,150) },
            new[] { new Placement("MachineGun", "MACHINE GUN", -32,2.85f,8), new Placement("SuperShotgun", "SUPER SHOTGUN", 36,3.75f,0), new Placement("LightningGun", "LIGHTNING GUN", -6,7.65f,70) },
            new[] { new Placement("MachineGun", "MACHINE GUN", -36,3.5f,-2), new Placement("SuperShotgun", "SUPER SHOTGUN", 6,6.5f,-34), new Placement("LightningGun", "LIGHTNING GUN", 42,10.7f,6) }
        };
        [MenuItem("Meatgrinder/Maps/Install expanded arsenal")]
        public static void Install()
        {
            const string root = "Assets/_Project/";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(root + "03_Prefabs/Pickups/Shotgun_Weapon.prefab");
            if (prefab == null) throw new InvalidOperationException("Base weapon pickup prefab is missing.");
            for (int index = 0; index < Scenes.Length; index++)
            {
                var scene = EditorSceneManager.OpenScene(root + "00_Scenes/Maps/" + Scenes[index] + ".unity", OpenSceneMode.Single);
                Physics.SyncTransforms();
                var parent = GameObject.Find("ProductContent");
                if (parent == null) throw new InvalidOperationException("ProductContent missing in " + scene.name);
                foreach (var placement in Layout[index])
                {
                    string name = "Supply_" + placement.Asset;
                    if (parent.transform.Find(name) != null) continue;
                    var definition = AssetDatabase.LoadAssetAtPath<PickupDefinition>(root + "02_ScriptableObjects/Pickups/" + placement.Asset + "_Weapon.asset");
                    if (definition == null) throw new InvalidOperationException("Missing definition " + placement.Asset);
                    // Reject positions without nearby collision support instead of placing an unreachable pickup.
                    if (!Physics.Raycast(placement.Position + Vector3.up * .2f, Vector3.down, out var floor, 1.2f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) || floor.normal.y < .75f)
                        throw new InvalidOperationException(scene.name + ": unsupported placement " + name);
                    var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                    instance.name = name;
                    instance.transform.SetParent(parent.transform, false);
                    instance.transform.position = placement.Position;
                    var data = new SerializedObject(instance.GetComponent<PickupController>());
                    data.FindProperty("definition").objectReferenceValue = definition;
                    data.ApplyModifiedPropertiesWithoutUndo();
                    var label = new GameObject("WeaponLabel");
                    label.transform.SetParent(instance.transform, false);
                    label.transform.localPosition = new Vector3(0, 1f, 0);
                    var text = label.AddComponent<TextMesh>();
                    text.text = placement.Label;
                    text.anchor = TextAnchor.MiddleCenter;
                    text.alignment = TextAlignment.Center;
                    text.characterSize = .1f;
                    text.fontSize = 48;
                    text.color = Color.white;
                }
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Could not save " + scene.name);
            }
            Debug.Log("[Maps] Expanded arsenal pickups installed. Layout and visuals require playtesting.");
        }
    }
}
