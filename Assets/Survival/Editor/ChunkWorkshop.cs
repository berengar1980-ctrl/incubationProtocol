using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SurvivalWorld.Editor
{
    public sealed class ChunkWorkshop : EditorWindow
    {
        int x=16,z=16;
        [MenuItem("Survival/Chunk bearbeiten")]
        static void ShowWindow()=>GetWindow<ChunkWorkshop>("Chunk Workshop");
        void OnGUI()
        {
            EditorGUILayout.HelpBox("32 × 32 Chunks. Terrain und Objekte lokal bearbeiten. Gleiche Dateien müssen auf Host und Client installiert sein.",MessageType.Info);
            x=EditorGUILayout.IntSlider("Chunk X",x,0,31);z=EditorGUILayout.IntSlider("Chunk Z",z,0,31);
            EditorGUILayout.LabelField("Weltursprung",WorldDefinition.Origin(new Vector2Int(x,z)).ToString());
            if(GUILayout.Button("Chunk erzeugen / Bearbeitungsszene öffnen"))Open();
            if(GUILayout.Button("Objekte aus Bearbeitungsszene übernehmen"))Commit();
            if(GUILayout.Button("Hauptszene öffnen"))ProjectSetup.Setup();
        }
        string BasePath=>ProjectSetup.Root+$"/Chunks/Chunk_{x:D2}_{z:D2}";
        WorldDefinition World=>AssetDatabase.LoadAssetAtPath<WorldDefinition>(ProjectSetup.WorldPath);
        void Open()
        {
            if(!World){Debug.LogError("Zuerst Projekt einrichten.");return;}
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            string path=BasePath+".unity";
            if(System.IO.File.Exists(path)){EditorSceneManager.OpenScene(path);return;}
            var world=World;var key=new Vector2Int(x,z);
            var existing=world.OverrideFor(key);
            var data=existing&&existing.terrain?existing.terrain:world.CreateTerrain(key);
            if(!AssetDatabase.Contains(data))AssetDatabase.CreateAsset(data,BasePath+"_Terrain.asset");
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var terrain=Terrain.CreateTerrainGameObject(data);terrain.name="Terrain - sculpt here";
            if(world.terrainMaterial)terrain.GetComponent<Terrain>().materialTemplate=world.terrainMaterial;
            var objects=new GameObject("Objects - edit children");
            objects.transform.position=WorldDefinition.Origin(key);world.Populate(key,objects.transform);
            objects.transform.position=Vector3.zero;
            var sun=new GameObject("Preview Sun").AddComponent<Light>();sun.type=LightType.Directional;sun.transform.rotation=Quaternion.Euler(45,135,0);
            EditorSceneManager.SaveScene(scene,path);
            Selection.activeGameObject=terrain;
            SceneView.lastActiveSceneView?.FrameSelected();
            Commit();
        }
        void Commit()
        {
            var scene=SceneManager.GetActiveScene();
            if(scene.path!=BasePath+".unity"){Debug.LogError("Zuerst die Bearbeitungsszene des ausgewählten Chunks öffnen.");return;}
            var world=World;if(!world)return;
            GameObject objects=null;Terrain terrain=null;
            foreach(var root in scene.GetRootGameObjects())
            {
                if(root.name=="Objects - edit children")objects=root;
                if(root.TryGetComponent<Terrain>(out var t))terrain=t;
            }
            if(!objects||!terrain){Debug.LogError("Terrain bzw. Objects-Wurzel fehlt.");return;}
            if(terrain.terrainData.size!=new Vector3(WorldDefinition.CellSize,WorldDefinition.Vertical,WorldDefinition.CellSize))
            {Debug.LogError("Terrain-Größe muss 500 × 220 × 500 bleiben.");return;}
            objects.transform.position=Vector3.zero;objects.transform.rotation=Quaternion.identity;objects.transform.localScale=Vector3.one;
            var prefab=PrefabUtility.SaveAsPrefabAsset(objects,BasePath+"_Objects.prefab");
            if(!prefab)return;
            var asset=world.OverrideFor(new Vector2Int(x,z));
            if(!asset)
            {
                asset=ScriptableObject.CreateInstance<ChunkOverride>();asset.cell=new Vector2Int(x,z);
                AssetDatabase.CreateAsset(asset,BasePath+"_Override.asset");
                var list=world.overrides;Array.Resize(ref list,list.Length+1);list[^1]=asset;world.overrides=list;
            }
            asset.terrain=terrain.terrainData;asset.objects=prefab;asset.replaceObjects=true;
            EditorUtility.SetDirty(asset);EditorUtility.SetDirty(world);EditorUtility.SetDirty(terrain.terrainData);
            EditorSceneManager.SaveScene(scene);AssetDatabase.SaveAssets();
            Debug.Log("Chunk übernommen: "+asset.cell);
        }
    }
}
