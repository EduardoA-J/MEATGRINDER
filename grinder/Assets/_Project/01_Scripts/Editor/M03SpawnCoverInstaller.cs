using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Meatgrinder.Editor
{
    // Targeted cover for the two cross-spawn sightlines identified in M03.
    // The central opening and both bridge stairways remain clear.
    public static class M03SpawnCoverInstaller
    {
        const string Path = "Assets/_Project/00_Scenes/Maps/M03/M03_RuinsOfTheForgotten.unity";

        [MenuItem("Meatgrinder/Maps/Install M03 spawn cover")]
        public static void Install()
        {
            var scene = EditorSceneManager.OpenScene(Path, OpenSceneMode.Single);
            var existing = GameObject.Find("M03_SpawnCover");
            if (existing != null)
            {
                Debug.Log("[M03] Spawn cover already installed; existing scene retained.");
                return;
            }
            var reference = GameObject.Find("PB_TempleFrontL");
            if (reference == null || reference.GetComponent<Renderer>() == null)
                throw new System.InvalidOperationException("M03 temple reference material is missing.");
            var parent = new GameObject("M03_SpawnCover");
            AddScreen(parent.transform, "WestSpawnScreen", new Vector3(-5.5f, 5.1f, 68f), reference.GetComponent<Renderer>().sharedMaterial);
            AddScreen(parent.transform, "EastSpawnScreen", new Vector3(4.5f, 5.1f, 68f), reference.GetComponent<Renderer>().sharedMaterial);
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene)) throw new System.InvalidOperationException("Could not save M03.");
            Debug.Log("[M03] Added two temple screens, preserving both stairs and the central passage.");
        }

        static void AddScreen(Transform parent, string name, Vector3 position, Material material)
        {
            var screen = GameObject.CreatePrimitive(PrimitiveType.Cube);
            screen.name = name;
            screen.transform.SetParent(parent, false);
            screen.transform.position = position;
            screen.transform.localScale = new Vector3(3f, 3f, .6f);
            screen.GetComponent<Renderer>().sharedMaterial = material;
        }
    }
}
