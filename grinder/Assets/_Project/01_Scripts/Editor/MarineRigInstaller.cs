using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Meatgrinder.Players;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;

namespace Meatgrinder.Editor
{
    // Derived generic rigs. Original FBX files are never rewritten. Bone placement/weights need art review.
    public static class MarineRigInstaller
    {
        const string Root = "Assets/_Project/";
        const string Output = Root + "05_ArtModels/Characters/Marines/";
        static readonly string[] Sources = { "20261110234906_b0c92559", "20261110235955_ece0d8da", "20261111001453_9a59cb6b", "20261111002122_967857ff" };
        static readonly string[] BoneNames = { "Hips", "Spine", "Chest", "Neck", "Head", "LeftUpperArm", "LeftLowerArm", "LeftHand", "RightUpperArm", "RightLowerArm", "RightHand", "LeftUpperLeg", "LeftLowerLeg", "LeftFoot", "RightUpperLeg", "RightLowerLeg", "RightFoot" };
        static readonly int[] Parents = { -1, 0, 1, 2, 3, 2, 5, 6, 2, 8, 9, 0, 11, 12, 0, 14, 15 };
        static Vector3[] BonePositions(float width) => new[]
        {
            new Vector3(0,.94f,0), new Vector3(0,1.1f,0), new Vector3(0,1.34f,0), new Vector3(0,1.55f,0), new Vector3(0,1.68f,0),
            new Vector3(-Mathf.Clamp(width*.52f,.24f,.42f),1.43f,0), new Vector3(-width*.8f,1.17f,0), new Vector3(-width*.95f,.94f,0),
            new Vector3(Mathf.Clamp(width*.52f,.24f,.42f),1.43f,0), new Vector3(width*.8f,1.17f,0), new Vector3(width*.95f,.94f,0),
            new Vector3(-.14f,.9f,0), new Vector3(-.14f,.49f,0), new Vector3(-.14f,.09f,.05f),
            new Vector3(.14f,.9f,0), new Vector3(.14f,.49f,0), new Vector3(.14f,.09f,.05f)
        };

        [MenuItem("Meatgrinder/Product/Prepare four Marine rigs")]
        public static void Install()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play Mode before rig authoring.");
            Directory.CreateDirectory(Output);
            Directory.CreateDirectory(Root + "02_ScriptableObjects/Resources/Marines");
            Directory.CreateDirectory(Root + "03_Prefabs/Players/Marines");
            AssetDatabase.Refresh();
            ConfigureRules();
            var controller = CreateController();
            var report = new System.Text.StringBuilder("Derived Marine generic rigs. Automatic skinning requires visual art review.\n");
            for (int index = 0; index < Sources.Length; index++)
            {
                string source = Root + "05_ArtModels/Imported/" + Sources[index] + ".fbx";
                var importer = (ModelImporter)AssetImporter.GetAtPath(source);
                if (importer == null) throw new FileNotFoundException(source);
                bool readable = importer.isReadable;
                GameObject instance = null, rig = null;
                try
                {
                    if (!readable) { importer.isReadable = true; importer.SaveAndReimport(); }
                    instance = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(source));
                    var filters = instance.GetComponentsInChildren<MeshFilter>();
                    if (filters.Length == 0) throw new InvalidOperationException("Missing Marine geometry: " + source);
                    var bounds = new Bounds();
                    bool first = true;
                    foreach (var filter in filters)
                        foreach (var vertex in filter.sharedMesh.vertices)
                        {
                            var point = instance.transform.InverseTransformPoint(filter.transform.TransformPoint(vertex));
                            if (first) { bounds = new Bounds(point, Vector3.zero); first = false; } else bounds.Encapsulate(point);
                        }
                    float scale = 1.8f / Mathf.Max(.01f, bounds.size.y);
                    rig = new GameObject("Marine" + (index + 1).ToString("00"));
                    var bones = new Transform[BoneNames.Length];
                    var positions = BonePositions(Mathf.Max(.3f, bounds.extents.x * scale));
                    for (int bone = 0; bone < bones.Length; bone++)
                    {
                        bones[bone] = new GameObject(BoneNames[bone]).transform;
                        bones[bone].SetParent(Parents[bone] < 0 ? rig.transform : bones[Parents[bone]], false);
                        bones[bone].position = positions[bone];
                    }
                    int vertices = 0;
                    foreach (var filter in filters)
                    {
                        Mesh mesh = UnityEngine.Object.Instantiate(filter.sharedMesh);
                        mesh.name = rig.name + "Skin";
                        var points = mesh.vertices;
                        var matrix = instance.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                        for (int i = 0; i < points.Length; i++)
                            points[i] = (matrix.MultiplyPoint3x4(points[i]) - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z)) * scale;
                        mesh.vertices = points;
                        var normals = mesh.normals;
                        for (int i = 0; i < normals.Length; i++) normals[i] = matrix.MultiplyVector(normals[i]).normalized;
                        mesh.normals = normals;
                        int sourceVertices = mesh.vertexCount;
                        if (sourceVertices > 200000) mesh = ReduceDenseMesh(mesh);
                        var weights = new BoneWeight[mesh.vertexCount];
                        points = mesh.vertices;
                        for (int i = 0; i < points.Length; i++)
                            weights[i] = index == 2 && points[i].y > .22f && points[i].y < .94f &&
                                (Mathf.Abs(points[i].z) > .15f || Mathf.Abs(points[i].x) > .28f) ?
                                new BoneWeight { boneIndex0 = 0, weight0 = 1 } : SkinWeight(points[i], positions);
                        mesh.boneWeights = weights;
                        mesh.bindposes = bones.Select(bone => bone.worldToLocalMatrix * rig.transform.localToWorldMatrix).ToArray();
                        mesh.RecalculateBounds();
                        int generatedVertices = mesh.vertexCount;
                        string meshPath = Output + rig.name + "-" + vertices + ".asset";
                        SaveAsset(mesh, meshPath);
                        var skin = new GameObject("Body" + vertices).AddComponent<SkinnedMeshRenderer>();
                        skin.transform.SetParent(rig.transform, false);
                        skin.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                        skin.sharedMaterials = filter.GetComponent<MeshRenderer>().sharedMaterials;
                        skin.bones = bones;
                        skin.rootBone = bones[0];
                        skin.localBounds = new Bounds(Vector3.up * .9f, new Vector3(2.5f, 2.5f, 2.5f));
                        skin.quality = SkinQuality.Bone4;
                        vertices += generatedVertices;
                        report.AppendLine(Sources[index] + ": source vertices=" + sourceVertices + ", derived=" + generatedVertices);
                    }
                    var animator = rig.AddComponent<Animator>();
                    animator.runtimeAnimatorController = controller;
                    animator.applyRootMotion = false;
                    animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                    string prefabPath = Root + "03_Prefabs/Players/Marines/" + rig.name + ".prefab";
                    var prefab = PrefabUtility.SaveAsPrefabAsset(rig, prefabPath);
                    string definitionPath = Root + "02_ScriptableObjects/Resources/Marines/" + rig.name + ".asset";
                    var definition = AssetDatabase.LoadAssetAtPath<MarineDefinition>(definitionPath);
                    if (definition == null) { definition = ScriptableObject.CreateInstance<MarineDefinition>(); AssetDatabase.CreateAsset(definition, definitionPath); }
                    var serialized = new SerializedObject(definition);
                    serialized.FindProperty("characterId").intValue = index;
                    serialized.FindProperty("displayName").stringValue = "MARINE " + (index + 1).ToString("00");
                    serialized.FindProperty("visualPrefab").objectReferenceValue = prefab;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                finally
                {
                    if (instance != null) UnityEngine.Object.DestroyImmediate(instance);
                    if (rig != null) UnityEngine.Object.DestroyImmediate(rig);
                    if (importer.isReadable != readable) { importer.isReadable = readable; importer.SaveAndReimport(); }
                }
            }
            AssetDatabase.SaveAssets();
            string reportPath = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Documentation/MARINE_RIG_REPORT.txt"));
            File.WriteAllText(reportPath, report.ToString());
            Debug.Log("[MarineRig] Four derived rigs and locomotion clips assigned.");
        }
        public static void PrepareAndCapture() { Install(); CaptureRigPreviews(); }

        public static void ConfigureRules()
        {
            var rules = AssetDatabase.LoadAssetAtPath<Meatgrinder.Networking.VersusRules>(Root + "02_ScriptableObjects/Resources/VersusRules.asset");
            if (rules == null) throw new InvalidOperationException("Missing VersusRules asset.");
            rules.CombatantPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "03_Prefabs/Players/LocalPlayer.prefab");
            rules.MaxHitscanRewindSeconds = .2f;
            EditorUtility.SetDirty(rules);
            AssetDatabase.SaveAssets();
        }

        // Authoring contact sheet: sample the actual skin and clips without starting Play Mode.
        public static void CaptureRigPreviews()
        {
            const int size = 320;
            var sheet = new Texture2D(size * 4, size * 3, TextureFormat.RGB24, false);
            string[] poses = { "Idle", "Run", "Jump" };
            for (int index = 0; index < 4; index++)
            for (int pose = 0; pose < poses.Length; pose++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "03_Prefabs/Players/Marines/Marine" + (index + 1).ToString("00") + ".prefab");
                var model = UnityEngine.Object.Instantiate(prefab);
                var preview = new PreviewRenderUtility();
                var bakedMeshes = new List<Mesh>();
                try
                {
                    var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Output + poses[pose] + ".anim");
                    clip.SampleAnimation(model, pose == 1 ? .25f : .5f);
                    preview.cameraFieldOfView = 40;
                    preview.camera.fieldOfView = 40;
                    preview.camera.transform.position = new Vector3(0, 1, 3.4f);
                    preview.camera.transform.LookAt(Vector3.up * .9f);
                    preview.camera.nearClipPlane = .01f; preview.camera.farClipPlane = 10;
                    preview.camera.clearFlags = CameraClearFlags.SolidColor;
                    preview.camera.backgroundColor = new Color(.08f, .08f, .08f);
                    preview.lights[0].intensity = 2.4f; preview.lights[1].intensity = 1.2f;
                    preview.BeginStaticPreview(new Rect(0, 0, size, size));
                    foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                    {
                        var baked = new Mesh(); skin.BakeMesh(baked); bakedMeshes.Add(baked);
                        for (int sub = 0; sub < baked.subMeshCount; sub++)
                            preview.DrawMesh(baked, skin.transform.localToWorldMatrix, skin.sharedMaterials[Math.Min(sub, skin.sharedMaterials.Length - 1)], sub);
                        // PreviewRenderUtility renders on the call below; defer releasing baked meshes.
                    }
                    preview.Render(true, false);
                    var frame = preview.EndStaticPreview();
                    sheet.SetPixels(index * size, (2 - pose) * size, size, size, frame.GetPixels());
                    UnityEngine.Object.DestroyImmediate(frame);
                }
                finally
                {
                    preview.Cleanup();
                    foreach (var mesh in bakedMeshes) UnityEngine.Object.DestroyImmediate(mesh);
                    UnityEngine.Object.DestroyImmediate(model);
                }
            }
            sheet.Apply();
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../Documentation/marine-rig-contact-sheet.png"));
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
        }

        static BoneWeight SkinWeight(Vector3 point, Vector3[] positions)
        {
            float outerWidth = Mathf.Abs(positions[7].x) / .95f;
            int[] candidates = point.y < .92f && Mathf.Abs(point.x) < outerWidth * .58f ?
                point.x < 0 ? new[] { 0, 11, 12, 13 } : new[] { 0, 14, 15, 16 } :
                Mathf.Abs(point.x) > outerWidth * .6f && point.y < 1.53f ?
                point.x < 0 ? new[] { 2, 5, 6, 7 } : new[] { 2, 8, 9, 10 } : new[] { 0, 1, 2, 3, 4 };
            var distances = candidates.Select(bone => (bone, distance: SegmentDistance(point, positions[bone],
                bone + 1 < positions.Length && Parents[bone + 1] == bone ? positions[bone + 1] : positions[bone] + Vector3.up * .08f)))
                .OrderBy(entry => entry.distance).Take(4).ToArray();
            float a = 1 / Mathf.Pow(Mathf.Max(.02f, distances[0].distance), 3);
            float b = 1 / Mathf.Pow(Mathf.Max(.02f, distances[1].distance), 3);
            float c = 1 / Mathf.Pow(Mathf.Max(.02f, distances[2].distance), 3);
            float d = 1 / Mathf.Pow(Mathf.Max(.02f, distances[3].distance), 3);
            float sum = a + b + c + d;
            return new BoneWeight { boneIndex0 = distances[0].bone, weight0 = a / sum, boneIndex1 = distances[1].bone, weight1 = b / sum,
                boneIndex2 = distances[2].bone, weight2 = c / sum, boneIndex3 = distances[3].bone, weight3 = d / sum };
        }
        static float SegmentDistance(Vector3 point, Vector3 a, Vector3 b)
        {
            var line = b - a;
            return Vector3.Distance(point, a + line * Mathf.Clamp01(Vector3.Dot(point - a, line) / Mathf.Max(.0001f, line.sqrMagnitude)));
        }

        static Mesh ReduceDenseMesh(Mesh source)
        {
            var vertices = source.vertices; var uv = source.uv; var normals = source.normals; var colors = source.colors;
            float cell = .006f;
            Mesh result;
            do
            {
                var lookup = new Dictionary<Vector3Int, int>();
                var points = new List<Vector3>(); var tex = new List<Vector2>(); var shade = new List<Color>(); var normal = new List<Vector3>();
                var counts = new List<int>(); var map = new int[vertices.Length];
                for (int i = 0; i < vertices.Length; i++)
                {
                    var key = Vector3Int.RoundToInt(vertices[i] / cell);
                    if (!lookup.TryGetValue(key, out int index))
                    {
                        lookup.Add(key, index = points.Count); points.Add(Vector3.zero); tex.Add(Vector2.zero); normal.Add(Vector3.zero); shade.Add(Color.clear); counts.Add(0);
                    }
                    map[i] = index; points[index] += vertices[i]; counts[index]++;
                    if (uv.Length > i) tex[index] += uv[i];
                    if (normals.Length > i) normal[index] += normals[i];
                    if (colors.Length > i) shade[index] += colors[i];
                }
                for (int i = 0; i < points.Count; i++) { points[i] /= counts[i]; tex[i] /= counts[i]; normal[i] = normal[i].normalized; shade[i] /= counts[i]; }
                result = new Mesh { name = source.name, indexFormat = IndexFormat.UInt32 };
                result.SetVertices(points); result.SetUVs(0, tex); result.SetNormals(normal);
                if (colors.Length > 0) result.SetColors(shade);
                result.subMeshCount = source.subMeshCount;
                for (int sub = 0; sub < source.subMeshCount; sub++)
                {
                    var triangles = source.GetTriangles(sub); var reduced = new List<int>();
                    for (int i = 0; i < triangles.Length; i += 3)
                    {
                        int a = map[triangles[i]], b = map[triangles[i + 1]], c = map[triangles[i + 2]];
                        if (a != b && a != c && b != c) { reduced.Add(a); reduced.Add(b); reduced.Add(c); }
                    }
                    result.SetTriangles(reduced, sub);
                }
                cell *= 1.5f;
                if (result.vertexCount > 200000) UnityEngine.Object.DestroyImmediate(result);
            } while (result == null);
            UnityEngine.Object.DestroyImmediate(source);
            return result;
        }

        static void SaveAsset(UnityEngine.Object asset, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
            if (existing == null) AssetDatabase.CreateAsset(asset, path);
            else { EditorUtility.CopySerialized(asset, existing); UnityEngine.Object.DestroyImmediate(asset); }
        }

        static AnimatorController CreateController()
        {
            string path = Output + "MarineLocomotion.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller != null) return controller;
            controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Crouching", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Alive", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Swing", AnimatorControllerParameterType.Float);
            var machine = controller.layers[0].stateMachine;
            string[] names = { "Idle", "Run", "Jump", "Crouch", "Melee", "Death" };
            foreach (var name in names)
            {
                var clip = new AnimationClip { name = name, frameRate = 30 };
                bool loop = name == "Idle" || name == "Run" || name == "Crouch";
                var settings = AnimationUtility.GetAnimationClipSettings(clip); settings.loopTime = loop; AnimationUtility.SetAnimationClipSettings(clip, settings);
                for (int bone = 0; bone < BoneNames.Length; bone++)
                {
                    string bonePath = BonePath(bone);
                    float run = name == "Run" ? (bone == 11 || bone == 8 ? 35 : bone == 14 || bone == 5 ? -35 : bone == 12 || bone == 15 ? 28 : 0) : 0;
                    float pose = name == "Jump" ? (bone == 11 || bone == 14 ? -35 : bone == 12 || bone == 15 ? 60 : bone == 5 || bone == 8 ? -30 : 0) :
                        name == "Crouch" ? (bone == 11 || bone == 14 ? -50 : bone == 12 || bone == 15 ? 85 : bone == 2 ? 15 : 0) :
                        name == "Melee" ? (bone == 8 ? -70 : bone == 9 ? -45 : bone == 2 ? -10 : 0) : name == "Death" && bone == 0 ? 85 : 0;
                    var curve = name == "Run" ? AnimationCurve.EaseInOut(0, -run, .25f, run) : AnimationCurve.EaseInOut(0, name == "Death" ? 0 : pose, 1, pose);
                    if (name == "Run") { curve.AddKey(.5f, -run); }
                    clip.SetCurve(bonePath, typeof(Transform), "localEulerAnglesRaw.x", curve);
                }
                if (name == "Crouch" || name == "Death")
                    clip.SetCurve("Hips", typeof(Transform), "localPosition.y", AnimationCurve.EaseInOut(0, name == "Death" ? .94f : .58f, 1, name == "Death" ? .2f : .58f));
                AssetDatabase.CreateAsset(clip, Output + name + ".anim");
                var state = machine.AddState(name); state.motion = clip; state.writeDefaultValues = true;
                if (name == "Idle") machine.defaultState = state;
                var transition = machine.AddAnyStateTransition(state);
                transition.hasExitTime = false; transition.duration = .12f; transition.canTransitionToSelf = false;
                transition.AddCondition(name == "Death" ? AnimatorConditionMode.IfNot : AnimatorConditionMode.If, 0, "Alive");
                if (name == "Death") continue;
                transition.AddCondition(name == "Jump" ? AnimatorConditionMode.IfNot : AnimatorConditionMode.If, 0, "Grounded");
                if (name == "Jump") continue;
                transition.AddCondition(name == "Crouch" ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, "Crouching");
                if (name == "Crouch") continue;
                transition.AddCondition(name == "Melee" ? AnimatorConditionMode.Greater : AnimatorConditionMode.Less, .01f, "Swing");
                if (name != "Melee") transition.AddCondition(name == "Run" ? AnimatorConditionMode.Greater : AnimatorConditionMode.Less, .1f, "Speed");
            }
            return controller;
        }
        static string BonePath(int index) => Parents[index] < 0 ? BoneNames[index] : BonePath(Parents[index]) + "/" + BoneNames[index];
    }
}
