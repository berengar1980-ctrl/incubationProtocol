using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Netcode;
using Unity.Netcode.Components;

namespace SurvivalWorld.Editor
{
    // Deliberately separate from ProjectSetup and BakedAssets; never regenerates the player.
    public static class ZombieSetup
    {
        public const string Source="Assets/Survival/ZombiesLocal/";
        public const string Output=ProjectSetup.Root+"/Zombies/";
        const string ResourcePrefab=Output+"Resources/Incubation/Zombie.prefab";
        static readonly string[] Required={"ZombieMesh.json","ZombieMotion.json","ZombieMotion.bytes","diffuse0.png","diffuse1.png","normal0.png","normal1.png"};
        static bool HasLocalData()=>Required.All(f=>File.Exists(Source+f));
        [InitializeOnLoadMethod]
        internal static void QueueAutomaticPrefab()
        {
            EditorApplication.delayCall-=AutomaticPrefab;
            EditorApplication.delayCall+=AutomaticPrefab;
        }
        static void AutomaticPrefab()
        {
            if(Application.isBatchMode||EditorApplication.isPlayingOrWillChangePlaymode)return;
            if(EditorApplication.isCompiling||EditorApplication.isUpdating){EditorApplication.delayCall+=AutomaticPrefab;return;}
            if(!HasLocalData()||AssetDatabase.LoadAssetAtPath<GameObject>(ResourcePrefab))return;
            try{EnsurePrefab(false);Debug.Log("Zombie-Prefab automatisch für die vorhandene Szene vorbereitet.");}catch(Exception e){Debug.LogError("Zombie-Setup: "+e.Message+" – bitte Survival > Zombies einrichten ausführen.");}
        }
        static GameObject EnsurePrefab(bool rebuild)
        {
            Directory.CreateDirectory(Output+"Resources/Incubation");AssetDatabase.Refresh();
            // Move the existing local prefab instead of creating a new GUID/network hash.
            string oldPath=Output+"Zombie.prefab";
            if(!AssetDatabase.LoadAssetAtPath<GameObject>(ResourcePrefab)&&AssetDatabase.LoadAssetAtPath<GameObject>(oldPath))
            {var error=AssetDatabase.MoveAsset(oldPath,ResourcePrefab);if(!string.IsNullOrEmpty(error))throw new IOException(error);}
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(ResourcePrefab);
            if(prefab&&!rebuild)return prefab;
            var manifest=AssetDatabase.LoadAssetAtPath<TextAsset>(Source+"ZombieMotion.json");
            var samples=AssetDatabase.LoadAssetAtPath<TextAsset>(Source+"ZombieMotion.bytes");
            if(!manifest||!samples)throw new InvalidDataException("Zombie-Daten wurden noch nicht importiert.");
            var data=JsonUtility.FromJson<ZombieMotion.Library>(manifest.text);
            var geometry=JsonUtility.FromJson<MeshData>(File.ReadAllText(Source+"ZombieMesh.json"));
            if(data.bones.Length!=65||data.parents.Length!=data.bones.Length||data.restHeads.Length!=data.bones.Length*3||data.clips.Length!=24||geometry.parts.Length!=2)
                throw new InvalidDataException("Zombie-Datenpaket unvollständig.");
            prefab=Build(data,geometry,manifest,samples);AssetDatabase.SaveAssets();return prefab;
        }
        [Serializable] sealed class MeshData
        {
            public float[] vertices,normals,uv,weights;
            public int[] joints;
            public Part[] parts;
        }
        [Serializable] sealed class Part {public int[] indices;}
        static Vector3 V(float[] a,int i)=>new Vector3(a[i],a[i+1],a[i+2]);
        [MenuItem("Survival/Zombies einrichten (lokale Daten)")]
        public static void Setup()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)return;
            if(!File.Exists(ProjectSetup.ScenePath))
                {EditorUtility.DisplayDialog("Zombies","Zuerst die vorhandene Survival-Szene einrichten.","OK");return;}
            if(!HasLocalData()&&!ImportLocalPackage())return;
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            try
            {
                var prefab=EnsurePrefab(true);
                var scene=EditorSceneManager.OpenScene(ProjectSetup.ScenePath);
                var net=UnityEngine.Object.FindFirstObjectByType<NetworkManager>();
                if(!net)throw new InvalidOperationException("Network Manager fehlt in Survival-Szene.");
                var director=UnityEngine.Object.FindFirstObjectByType<ZombieDirector>();
                if(!director)director=new GameObject("Zombie Director").AddComponent<ZombieDirector>();
                director.manager=net;director.zombiePrefab=prefab;
                EditorUtility.SetDirty(director);EditorSceneManager.MarkSceneDirty(scene);
                EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
                Debug.Log("Zombies eingerichtet: 24 lokale Clips, eigener NPC-Treiber. Spieler-Prefab unverändert.");
            }
            catch(Exception e){Debug.LogException(e);EditorUtility.DisplayDialog("Zombie-Setup fehlgeschlagen",e.Message,"OK");}
        }
        static bool ImportLocalPackage()
        {
            string missing=string.Join(", ",Required.Where(f=>!File.Exists(Source+f)));
            if(!EditorUtility.DisplayDialog("Lokale Zombie-Daten fehlen",
                "Fehlende Dateien: "+missing+"\n\nWähle Zombie_Lokalpaket.zip. Nur die sieben Zombie-Dateien werden nach "+Source+" kopiert. Spieler-Assets bleiben unverändert.",
                "ZIP auswählen","Abbrechen"))return false;
            string path=EditorUtility.OpenFilePanel("Zombie_Lokalpaket.zip auswählen","","zip");
            if(string.IsNullOrEmpty(path))return false;
            try
            {
                using(var file=File.OpenRead(path))
                using(var zip=new ZipArchive(file,ZipArchiveMode.Read))
                {
                    // Never extract arbitrary paths from the archive; only the known local zombie assets.
                    var entries=Required.Select(f=>zip.GetEntry(Source+f)).ToArray();
                    if(entries.Any(e=>e==null||e.Length==0))throw new InvalidDataException("Das ZIP ist nicht das vollständige Zombie_Lokalpaket.zip.");
                    Directory.CreateDirectory(Source);
                    for(int i=0;i<Required.Length;i++)
                    {
                        using(var source=entries[i].Open())
                        using(var destination=File.Create(Source+Required[i]))source.CopyTo(destination);
                    }
                }
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                return HasLocalData();
            }
            catch(Exception e)
            {
                Debug.LogException(e);
                EditorUtility.DisplayDialog("Zombie-Import fehlgeschlagen",e.Message,"OK");return false;
            }
        }
        static Material MaterialFor(int index)
        {
            string normalPath=Source+"normal"+index+".png";
            if(AssetImporter.GetAtPath(normalPath) is TextureImporter importer&&importer.textureType!=TextureImporterType.NormalMap)
            {importer.textureType=TextureImporterType.NormalMap;importer.SaveAndReimport();}
            string path=Output+"Zombie_"+index+".mat";
            var mat=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!mat)
            {
                var shader=Shader.Find("Universal Render Pipeline/Lit");
                if(!shader)throw new InvalidOperationException("URP Lit fehlt.");
                mat=new Material(shader);AssetDatabase.CreateAsset(mat,path);
            }
            mat.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Source+"diffuse"+index+".png"));
            mat.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));mat.EnableKeyword("_NORMALMAP");
            mat.SetFloat("_Smoothness",.17f);EditorUtility.SetDirty(mat);return mat;
        }
        static GameObject Build(ZombieMotion.Library d,MeshData g,TextAsset manifest,TextAsset samples)
        {
            var root=new GameObject("Zombie");
            try
            {
                root.AddComponent<NetworkObject>();var nt=root.AddComponent<NetworkTransform>();nt.Interpolate=true;
                var cc=root.AddComponent<CharacterController>();cc.height=1.77f;cc.radius=.32f;cc.center=Vector3.up*.885f;cc.stepOffset=.25f;cc.slopeLimit=50;cc.skinWidth=.035f;
                var visual=new GameObject("Ch10 Visual");visual.transform.SetParent(root.transform,false);
                var bones=new Transform[d.bones.Length];var bind=new Matrix4x4[bones.Length];
                for(int i=0;i<bones.Length;i++)
                {
                    int parent=d.parents[i];if(parent>=i||parent< -1||(i==0&&parent!=-1)||(i>0&&parent<0))throw new InvalidDataException("Zombie-Bone-Hierarchie ungültig.");
                    var b=new GameObject(d.bones[i]).transform;b.SetParent(parent<0?visual.transform:bones[parent],false);
                    b.localPosition=V(d.restHeads,i*3)-(parent<0?Vector3.zero:V(d.restHeads,parent*3));bones[i]=b;
                    bind[i]=b.worldToLocalMatrix*visual.transform.localToWorldMatrix;
                }
                int n=g.vertices.Length/3;
                var mesh=new Mesh{name="Ch10 Zombie",indexFormat=n>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                var verts=new Vector3[n];var normals=new Vector3[n];var uv=new Vector2[n];var weights=new BoneWeight[n];
                for(int i=0;i<n;i++)
                {
                    verts[i]=V(g.vertices,i*3);normals[i]=V(g.normals,i*3);uv[i]=new Vector2(g.uv[i*2],g.uv[i*2+1]);int k=i*4;
                    weights[i]=new BoneWeight{boneIndex0=g.joints[k],boneIndex1=g.joints[k+1],boneIndex2=g.joints[k+2],boneIndex3=g.joints[k+3],weight0=g.weights[k],weight1=g.weights[k+1],weight2=g.weights[k+2],weight3=g.weights[k+3]};
                }
                mesh.vertices=verts;mesh.normals=normals;mesh.uv=uv;mesh.boneWeights=weights;mesh.bindposes=bind;
                mesh.subMeshCount=g.parts.Length;for(int i=0;i<g.parts.Length;i++)mesh.SetTriangles(g.parts[i].indices,i);
                mesh.RecalculateBounds();mesh.RecalculateTangents();
                string meshPath=Output+"Ch10.asset";var saved=AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                if(saved){EditorUtility.CopySerialized(mesh,saved);UnityEngine.Object.DestroyImmediate(mesh);mesh=saved;EditorUtility.SetDirty(mesh);}
                else AssetDatabase.CreateAsset(mesh,meshPath);
                var skin=visual.AddComponent<SkinnedMeshRenderer>();skin.sharedMesh=mesh;skin.bones=bones;skin.rootBone=bones[0];
                skin.sharedMaterials=Enumerable.Range(0,g.parts.Length).Select(MaterialFor).ToArray();
                skin.localBounds=new Bounds(Vector3.up*.8f,new Vector3(4,4,4));skin.updateWhenOffscreen=false;
                var motion=root.AddComponent<ZombieMotion>();motion.manifest=manifest;motion.samples=samples;motion.bones=bones;
                root.AddComponent<ZombieAgent>().motion=motion;
                var prefab=PrefabUtility.SaveAsPrefabAsset(root,ResourcePrefab);
                if(!prefab)throw new InvalidOperationException("Zombie-Prefab konnte nicht gespeichert werden.");
                return prefab;
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
    }
    // Copying local data into an already open project also triggers generation, without a script reload.
    internal sealed class ZombieLocalImportWatcher : AssetPostprocessor
    {
        static void OnPostprocessAllAssets(string[] imported,string[] deleted,string[] moved,string[] movedFrom)
        {
            if(imported.Any(p=>p.StartsWith(ZombieSetup.Source,StringComparison.Ordinal))||
                moved.Any(p=>p.StartsWith(ZombieSetup.Source,StringComparison.Ordinal)))
                ZombieSetup.QueueAutomaticPrefab();
        }
    }

}
