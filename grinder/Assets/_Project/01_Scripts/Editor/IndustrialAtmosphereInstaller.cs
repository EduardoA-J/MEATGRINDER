using System;
using System.IO;
using System.Linq;
using Meatgrinder.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Meatgrinder.Editor
{
    // Additive authoring only. Never calls MapAuthor/ProductSceneInstaller.Install.
    public static class IndustrialAtmosphereInstaller
    {
        const string Art = "Assets/_Project/05_ArtModels/Environment/IndustrialAtmosphere/";
        const string Data = "Assets/_Project/02_ScriptableObjects/Presentation/Atmosphere/";
        const string Group = "IndustrialAtmosphere";
        static readonly Color[] Fog = { new(.14f,.17f,.14f), new(.23f,.27f,.17f), new(.42f,.32f,.19f), new(.48f,.51f,.5f) };

        public static void RefreshAndCapture() { Install(); Capture(); }

        [MenuItem("Meatgrinder/Art/Capture authored atmosphere")]
        public static void Capture()
        {
            const string output="../Documentation/visual-review/industrial-atmosphere";
            Directory.CreateDirectory(output);
            var setup=EditorSceneManager.GetSceneManagerSetup();
            try
            {
                Vector3[] eye={new(42,22,-42),new(130,90,-155),new(40,25,-26),new(40,32,-43)};
                Vector3[] target={new(0,3,20),new(0,15,30),new(0,6,35),new(0,6,0)};
                for(int i=0;i<4;i++)
                {
                    EditorSceneManager.OpenScene("Assets/_Project/00_Scenes/Maps/M0"+(i+1)+"/"+ProductSceneInstaller.MapNames[i]+".unity");
                    foreach(var old in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) old.enabled=false;
                    var go=new GameObject("AuthoringCamera",typeof(Camera)); var camera=go.GetComponent<Camera>();
                    camera.transform.position=eye[i]; camera.transform.LookAt(target[i]);
                    camera.fieldOfView=72; camera.nearClipPlane=.08f; camera.farClipPlane=1500;
                    camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Fog[i]; camera.allowHDR=true;
                    var data=camera.GetUniversalAdditionalCameraData(); data.renderPostProcessing=true; data.requiresDepthTexture=true;
                    var rt=new RenderTexture(1280,720,24,RenderTextureFormat.ARGBHalf);
                    camera.targetTexture=rt;
                    camera.Render(); camera.Render();
                    RenderTexture.active=rt;
                    var texture=new Texture2D(1280,720,TextureFormat.RGB24,false);
                    texture.ReadPixels(new Rect(0,0,1280,720),0,0); texture.Apply();
                    // ARGBHalf is linear; PNG viewers expect display-referred RGB.
                    var pixels=texture.GetPixels();
                    for(int pixel=0;pixel<pixels.Length;pixel++) pixels[pixel]=pixels[pixel].gamma;
                    texture.SetPixels(pixels); texture.Apply();
                    File.WriteAllBytes(output+"/M0"+(i+1)+".png",texture.EncodeToPNG());
                    RenderTexture.active=null; camera.targetTexture=null;
                    UnityEngine.Object.DestroyImmediate(texture); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(go);
                }
                string[] shaders={"MEATGRINDER/World Triplanar PBR","MEATGRINDER/Bounded Volumetric Mist"};
                foreach(var name in shaders)
                {
                    var shader=Shader.Find(name);
                    foreach(var message in ShaderUtil.GetShaderMessages(shader))
                        if(message.severity==UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error)
                            throw new InvalidOperationException(name+": "+message.message);
                }
                File.WriteAllText(output+"/authoring.txt","Rendered M01–M04 in Editor; shader error inspection passed. No multiplayer/gameplay tests. "+DateTime.UtcNow.ToString("O"));
            }
            finally { if(!Application.isBatchMode) EditorSceneManager.RestoreSceneManagerSetup(setup); }
        }

        [MenuItem("Meatgrinder/Art/Add industrial atmosphere to existing maps")]
        public static void Install()
        {
            if (EditorApplication.isPlaying || Enumerable.Range(0, SceneManager.sceneCount).Any(i=>SceneManager.GetSceneAt(i).isDirty))
                throw new InvalidOperationException("Save scenes and stop Play Mode before additive authoring.");
            Directory.CreateDirectory(Art); Directory.CreateDirectory(Data); AssetDatabase.Refresh();
            var setup = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                var concrete = Surface("FormworkConcrete", new(.43f,.42f,.37f), 0, .34f, 0, 0);
                var damp = Surface("DampConcrete", new(.32f,.34f,.27f), 0, .4f, .55f, 0);
                var sand = Surface("AridFormwork", new(.57f,.45f,.3f), 0, .24f, 0, 0);
                var rust = Surface("OxidizedSteel", new(.35f,.21f,.12f), .78f, .3f, 0, 1);
                var grating = Surface("SteelGrating", new(.3f,.31f,.28f), .85f, .4f, 0, 2);
                var deck = DeckPrefab(grating, rust);
                for (int index=0; index<4; index++) Dress(index, index==2?sand:index==1?damp:concrete, rust, deck);
                AssetDatabase.SaveAssets();
                Debug.Log("Industrial atmosphere: additive M01–M04 authoring complete. No gameplay tests executed.");
            }
            finally { if (!Application.isBatchMode) EditorSceneManager.RestoreSceneManagerSetup(setup); }
        }

        static Material Surface(string name, Color tint, float metal, float smooth, float moss, int kind)
        {
            string path=Art+name+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m!=null) return m; // Preserve authored adjustments on subsequent runs.
            const int size=256;
            var albedo=new Texture2D(size,size,TextureFormat.RGBA32,false);
            var mask=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
            var normal=new Texture2D(size,size,TextureFormat.RGBA32,false,true);
            var heights=new float[size*size];
            for(int y=0;y<size;y++) for(int x=0;x<size;x++)
            {
                float u=x/(float)size, v=y/(float)size;
                // Periodic signals keep tiled edges continuous; mask packs M/AO/S/height.
                float grain=(Mathf.Sin(u*Mathf.PI*86+Mathf.Sin(v*Mathf.PI*24))*Mathf.Sin(v*Mathf.PI*114))*.5f+.5f;
                float seam=(x%64<2 || y%128<2)?.35f:1;
                float h=kind==2 ? ((x%32<6 || y%32<6)?.9f:.12f) : seam*(.55f+grain*.22f);
                heights[y*size+x]=h;
                float variation=.73f+grain*.32f;
                Color c=tint*variation*(kind==2 ? Mathf.Lerp(.32f,1,h) : seam);
                c.a=1; albedo.SetPixel(x,y,c);
                mask.SetPixel(x,y,new Color(kind==1 ? .5f+grain*.5f : 1, .55f+h*.45f, .45f+grain*.5f,h));
            }
            for(int y=0;y<size;y++) for(int x=0;x<size;x++)
            {
                float dx=heights[y*size+(x+1)%size]-heights[y*size+(x+size-1)%size];
                float dy=heights[((y+1)%size)*size+x]-heights[((y+size-1)%size)*size+x];
                Vector3 n=new Vector3(-dx*2,-dy*2,1).normalized;
                normal.SetPixel(x,y,new Color(n.x*.5f+.5f,n.y*.5f+.5f,n.z*.5f+.5f,1));
            }
            Texture2D Save(Texture2D texture,string suffix,bool linear)
            {
                string file=Art+name+suffix+".png"; File.WriteAllBytes(file,texture.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(file);
                var importer=(TextureImporter)AssetImporter.GetAtPath(file);
                importer.sRGBTexture=!linear; importer.wrapMode=TextureWrapMode.Repeat; importer.mipmapEnabled=true;
                importer.textureCompression=TextureImporterCompression.Uncompressed; importer.SaveAndReimport();
                return AssetDatabase.LoadAssetAtPath<Texture2D>(file);
            }
            m=new Material(Shader.Find("MEATGRINDER/World Triplanar PBR"));
            m.SetTexture("_BaseMap",Save(albedo,"_Albedo",false)); m.SetTexture("_MaskMap",Save(mask,"_Mask",true));
            m.SetTexture("_NormalMap",Save(normal,"_Normal",true)); m.SetFloat("_Metallic",metal);
            m.SetFloat("_Smoothness",smooth); m.SetFloat("_Moss",moss); m.SetFloat("_WorldScale",kind==2?1.5f:.28f);
            AssetDatabase.CreateAsset(m,path); return m;
        }

        static GameObject Piece(Transform parent,string name,Vector3 position,Vector3 scale,Material m,bool solid=false)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube); go.name=name; go.transform.SetParent(parent,false);
            go.transform.localPosition=position; go.transform.localScale=scale;
            go.GetComponent<Renderer>().sharedMaterial=m;
            if(!solid) UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.isStatic=true; return go;
        }
        static GameObject DeckPrefab(Material grating,Material rust)
        {
            string path=Art+"ScaffoldDeck.prefab";
            var existing=AssetDatabase.LoadAssetAtPath<GameObject>(path); if(existing!=null) return existing;
            var root=new GameObject("ScaffoldDeck");
            Piece(root.transform,"GratingDeck",Vector3.zero,new(2.6f,.16f,3),grating,true);
            for(int side=-1;side<=1;side+=2)
            {
                Piece(root.transform,"EdgeBeam",new(side*1.3f,-.15f,0),new(.12f,.3f,3),rust);
                // Side rails only: open ends preserve traversal.
                Piece(root.transform,"Rail",new(side*1.3f,.95f,0),new(.08f,.08f,3),rust);
                for(int end=-1;end<=1;end+=2) Piece(root.transform,"Post",new(side*1.3f,.45f,end*1.35f),new(.08f,1,.08f),rust);
            }
            var result=PrefabUtility.SaveAsPrefabAsset(root,path); UnityEngine.Object.DestroyImmediate(root); return result;
        }

        static void Dress(int index,Material concrete,Material rust,GameObject deck)
        {
            string path="Assets/_Project/00_Scenes/Maps/M0"+(index+1)+"/"+ProductSceneInstaller.MapNames[index]+".unity";
            var scene=EditorSceneManager.OpenScene(path);
            var existing=scene.GetRootGameObjects().FirstOrDefault(g=>g.name==Group);
            if(existing!=null)
            {
                TuneExisting(scene,index,existing.transform,deck);
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); return;
            }
            var geometry=UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                .Where(r=>r.gameObject.scene==scene && r.name.StartsWith("PB_") && !r.name.Contains("Gem")).ToArray();
            if(geometry.Length==0) throw new InvalidOperationException("No existing map geometry in "+path);
            Bounds bounds=geometry[0].bounds; foreach(var r in geometry) bounds.Encapsulate(r.bounds);
            // Select concrete architecture, keeping item colours, doors, signs, hazards and metal intact.
            foreach(var r in geometry)
            {
                string n=r.name.ToLowerInvariant();
                if(n.Contains("wall")||n.Contains("tower")||n.Contains("pillar")||n.Contains("temple")||n.Contains("buttress"))
                    r.sharedMaterial=concrete;
            }
            var root=new GameObject(Group);
            var atmosphere=root.AddComponent<MapAtmosphere>();
            string dataPath=Data+"M0"+(index+1)+".asset";
            var profile=AssetDatabase.LoadAssetAtPath<MapAtmosphereProfile>(dataPath);
            if(profile==null)
            {
                profile=ScriptableObject.CreateInstance<MapAtmosphereProfile>();
                profile.FogColor=Fog[index]; profile.HeightColor=index==2?new(.62f,.48f,.29f):new(.62f,.65f,.59f);
                profile.FogDensity=index==1?.0022f:.004f; profile.HeightBlend=index==1?100:45;
                AssetDatabase.CreateAsset(profile,dataPath);
            }
            atmosphere.Profile=profile;
            RenderSettings.fog=true; RenderSettings.fogColor=profile.FogColor; RenderSettings.fogDensity=profile.FogDensity;
            RenderSettings.fogMode=FogMode.ExponentialSquared;
            // Peripheral towers add scale without obstructing the existing playable footprint.
            for(int i=0;i<6;i++)
            {
                float angle=(i/6f)*Mathf.PI*2;
                Vector3 p=bounds.center+new Vector3(Mathf.Cos(angle)*(bounds.extents.x+24),0,Mathf.Sin(angle)*(bounds.extents.z+24));
                float h=index==1?90+i%3*20:38+i%3*13;
                p.y=bounds.min.y+h*.5f;
                Piece(root.transform,"PeripheralMonolith",p,new(11,h,9),concrete);
                for(int rib=-2;rib<=2;rib++) Piece(root.transform,"FormworkRib",p+new Vector3(rib*2,0,-4.7f),new(.25f,h,.45f),rust);
            }
            // New modular decks only connect nearby elevated surfaces already present in the map.
            var platforms=geometry.Where(r=> { var n=r.name.ToLowerInvariant(); return (n.Contains("platform")||n.Contains("landing")||n.Contains("mezz")||n.Contains("terrace")) && r.bounds.size.y<2; }).ToArray();
            int bridges=0;
            for(int a=0;a<platforms.Length && bridges<2;a++) for(int b=a+1;b<platforms.Length && bridges<2;b++)
            {
                var pa=platforms[a].bounds; var pb=platforms[b].bounds;
                Vector3 start=new(pa.center.x,pa.max.y+.1f,pa.center.z), end=new(pb.center.x,pb.max.y+.1f,pb.center.z);
                float length=Vector3.Distance(start,end);
                if(length<5||length>12||Mathf.Abs(start.y-end.y)>1.5f||Mathf.Min(start.y,end.y)<2) continue;
                var direction=(end-start).normalized;
                // Only bridge a genuine free gap; do not place a platform through existing walls.
                Physics.SyncTransforms();
                if(Physics.Raycast(start+Vector3.up*.8f,direction,length,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)) continue;
                var instance=(GameObject)PrefabUtility.InstantiatePrefab(deck,root.transform);
                instance.name="ScaffoldLink_"+bridges++; instance.transform.position=(start+end)*.5f;
                instance.transform.rotation=Quaternion.LookRotation(direction); instance.transform.localScale=new(1,1,length/3);
            }
            var mist=new Renderer[2];
            for(int zone=0;zone<2;zone++)
            {
                string materialPath=Art+"M0"+(index+1)+"_Mist"+zone+".mat";
                var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
                if(material==null)
                {
                    material=new Material(Shader.Find("MEATGRINDER/Bounded Volumetric Mist"));
                    material.SetColor("_Color",zone==0?profile.FogColor:profile.HeightColor);
                    material.SetFloat("_Density",zone==0?.004f:.007f); AssetDatabase.CreateAsset(material,materialPath);
                }
                Vector3 size=new(bounds.size.x+40,zone==0?12:30,bounds.size.z+40);
                Vector3 center=new(bounds.center.x,zone==0?bounds.min.y+3:bounds.max.y+20,bounds.center.z);
                var go=Piece(root.transform,zone==0?"LowDriftingMist":"HighVoidMist",center,size,material);
                mist[zone]=go.GetComponent<Renderer>(); mist[zone].shadowCastingMode=ShadowCastingMode.Off; mist[zone].receiveShadows=false;
            }
            atmosphere.Mist=mist;
            PostProcessing(root.transform,index,bounds);
            TuneExisting(scene,index,root.transform,deck);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        }

        static void TuneExisting(Scene scene,int index,Transform root,GameObject deck)
        {
            RenderSettings.ambientMode=AmbientMode.Trilight;
            RenderSettings.ambientSkyColor=index==2?new(.65f,.58f,.45f):new(.48f,.52f,.43f);
            RenderSettings.ambientEquatorColor=new(.31f,.32f,.28f);
            RenderSettings.ambientGroundColor=new(.18f,.17f,.14f);
            var sun=UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l=>l.type==LightType.Directional);
            if(sun!=null) { sun.intensity=index==2?2.1f:1.7f; sun.shadowStrength=.8f; }
            var scaffolds=root.Find("RouteScaffolds");
            if(scaffolds==null || scaffolds.childCount==0)
            {
                var group=scaffolds;
                if(group==null) { group=new GameObject("RouteScaffolds").transform; group.SetParent(root,false); }
                var platforms=UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)
                    .Where(r=>r.gameObject.scene==scene && r.name.StartsWith("PB_") && !r.name.Contains("Stairs") &&
                        (r.name.Contains("Bridge")||r.name.Contains("Terrace")||r.name.Contains("Mezz")||r.name.Contains("Landing")) &&
                        r.bounds.size.y<15 && r.bounds.size.x>=1.4f && r.bounds.size.z>=2 && r.bounds.max.y>=2)
                    .OrderBy(r=>r.name,StringComparer.Ordinal).Take(2);
                foreach(var platform in platforms)
                {
                    var go=(GameObject)PrefabUtility.InstantiatePrefab(deck,group);
                    go.name="GratedRoute_"+platform.name;
                    go.transform.position=new(platform.bounds.center.x,platform.bounds.max.y+.08f,platform.bounds.center.z);
                    go.transform.localScale=new(Mathf.Min(1,platform.bounds.size.x/2.6f),1,Mathf.Min(1,platform.bounds.size.z/3));
                }
            }
            if(root.Find("RoughSurfaceReflections")==null)
            {
                string path=Art+"M0"+(index+1)+"_Environment.cubemap";
                var cube=AssetDatabase.LoadAssetAtPath<Cubemap>(path);
                if(cube==null)
                {
                    cube=new Cubemap(32,TextureFormat.RGBA32,true);
                    for(int face=0;face<6;face++)
                    {
                        var pixels=new Color[32*32];
                        for(int y=0;y<32;y++) for(int x=0;x<32;x++)
                            pixels[y*32+x]=Color.Lerp(Fog[index]*.35f,RenderSettings.ambientSkyColor,face==2?1:face==3?0:y/31f);
                        cube.SetPixels(pixels,(CubemapFace)face);
                    }
                    cube.Apply(true,false); AssetDatabase.CreateAsset(cube,path);
                }
                var go=new GameObject("RoughSurfaceReflections"); go.transform.SetParent(root,false);
                var probe=go.AddComponent<ReflectionProbe>(); probe.mode=ReflectionProbeMode.Custom;
                probe.customBakedTexture=cube; probe.size=new(1600,600,1600); probe.blendDistance=25;
                probe.intensity=.65f; probe.boxProjection=false;
            }
            DynamicGI.UpdateEnvironment();
        }

        static void PostProcessing(Transform parent,int index,Bounds bounds)
        {
            VolumeProfile Profile(string suffix,float bloomIntensity,float exposure,Color filter)
            {
                string path=Data+"M0"+(index+1)+suffix+".asset";
                var p=AssetDatabase.LoadAssetAtPath<VolumeProfile>(path); if(p!=null) return p;
                p=ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(p,path);
                var tone=p.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
                var bloom=p.Add<Bloom>(true); bloom.intensity.Override(bloomIntensity); bloom.threshold.Override(1.15f);
                var colour=p.Add<ColorAdjustments>(true); colour.postExposure.Override(exposure); colour.contrast.Override(13); colour.colorFilter.Override(filter);
                var vignette=p.Add<Vignette>(true); vignette.intensity.Override(.14f); vignette.smoothness.Override(.35f);
                foreach(var c in p.components) AssetDatabase.AddObjectToAsset(c,p);
                EditorUtility.SetDirty(p); return p;
            }
            var global=new GameObject("MapVolume"); global.transform.SetParent(parent,false);
            var volume=global.AddComponent<Volume>(); volume.isGlobal=true; volume.priority=1;
            volume.sharedProfile=Profile("_Base",index==2?.4f:.22f,0,Color.white);
            var dark=new GameObject("DarkCanyonVolume"); dark.transform.SetParent(parent,false);
            dark.transform.position=bounds.center+new Vector3(-bounds.extents.x*.45f,0,0);
            var box=dark.AddComponent<BoxCollider>(); box.isTrigger=true; box.size=new(bounds.size.x*.3f,35,bounds.size.z*.7f);
            var local=dark.AddComponent<Volume>(); local.isGlobal=false; local.priority=2; local.blendDistance=12;
            local.sharedProfile=Profile("_Canyon",.18f,-.25f,new(.9f,.93f,.88f));
            var sun=UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l=>l.type==LightType.Directional);
            if(sun!=null) { sun.shadows=LightShadows.Soft; sun.color=index==2?new(1,.79f,.51f):new(.91f,.94f,.81f); sun.transform.rotation=Quaternion.Euler(22,index==2?-35:125,0); }
            foreach(var camera in UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
            { var data=camera.GetUniversalAdditionalCameraData(); data.renderPostProcessing=true; data.requiresDepthTexture=true; }
        }
    }
}
