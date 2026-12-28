using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;

namespace SurvivalWorld.Editor
{
    public static class ProjectSetup
    {
        public const string Root="Assets/Survival/Generated", ScenePath=Root+"/Scenes/Survival.unity";
        public const string WorldPath=Root+"/World.asset";
        [InitializeOnLoadMethod]
        static void FirstImport()
        {
            EditorApplication.delayCall+=()=>{
                if(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || Application.isBatchMode || File.Exists(ScenePath))return;
                if(UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty)
                {Debug.Log("Survival: Setup über Survival > Projekt einrichten starten.");return;}
                try{Setup();}catch(Exception e){Debug.LogException(e);}
            };
        }
        [MenuItem("Survival/Projekt einrichten oder öffnen")]
        public static void Setup()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)return;
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            foreach(var dir in new[]{"","/Scenes","/Prefabs","/Materials","/Terrain","/Chunks"})Directory.CreateDirectory(Root+dir);
            AssetDatabase.Refresh();
            ConfigureUrp();PlayerSettings.runInBackground=true;PlayerSettings.productName="incubationProtocol";PlayerSettings.companyName="incubationProtocol";
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64,false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,new[]{GraphicsDeviceType.Direct3D11});
            ImportedAssets.ConvertMaterials();
            var world=AssetDatabase.LoadAssetAtPath<WorldDefinition>(WorldPath);
            if(!world){world=ScriptableObject.CreateInstance<WorldDefinition>();AssetDatabase.CreateAsset(world,WorldPath);}
            if(!world.grass)world.grass=Layer("Meadow",new Color(.25f,.37f,.19f));
            if(!world.dirt)world.dirt=Layer("Road",new Color(.39f,.35f,.28f));
            if(!world.rock)world.rock=Layer("Rock",new Color(.38f,.37f,.35f));
            if(!world.terrainMaterial)
            {
                var path=Root+"/Materials/Terrain.mat";world.terrainMaterial=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(!world.terrainMaterial){var shader=Shader.Find("Universal Render Pipeline/Terrain/Lit");if(shader){world.terrainMaterial=new Material(shader);AssetDatabase.CreateAsset(world.terrainMaterial,path);}}
            }
            var wood=Mat("Wood",new Color(.35f,.26f,.17f));
            var concrete=Mat("Concrete",new Color(.59f,.57f,.49f));
            var roof=Mat("Roof",new Color(.23f,.27f,.28f));
            var leaves=Mat("Leaves",new Color(.16f,.31f,.16f));
            var steel=Mat("Steel",new Color(.25f,.32f,.35f));
            var crate=Mat("Supply",new Color(.73f,.45f,.13f));
            var jacket=Mat("Character",new Color(.23f,.39f,.45f));
            var lakeMat=Mat("Water",new Color(.13f,.29f,.33f)); lakeMat.SetFloat("_Smoothness",.72f);
            if(!world.waterSurface)world.waterSurface=Prefab("WaterSurface",()=>{var g=new GameObject("Lake");Part(g,"Water",PrimitiveType.Cylinder,Vector3.zero,new Vector3(190,.02f,190),lakeMat,false);return g;});
            if(!world.house)world.house=Prefab("House",()=>Building("House",8,6,concrete,wood,roof));
            if(!world.shed)world.shed=Prefab("Shed",()=>Building("Shed",5,4,wood,wood,roof));
            var plaster=Mat("Plaster",new Color(.72f,.68f,.57f));var brick=Mat("Brick",new Color(.52f,.29f,.22f));
            var asphalt=Mat("Asphalt",new Color(.20f,.22f,.22f));var paint=Mat("Road markings",new Color(.85f,.81f,.66f));
            Mat("Window",new Color(.30f,.50f,.56f));var tiles=Mat("Tile",new Color(.52f,.53f,.48f));
            world.residentialBuildings=new[]{
                Prefab("Cottage",()=>Building("Cottage",8,7,plaster,wood,roof,1)),
                Prefab("BrickHouse",()=>Building("Brick house",9,7,brick,wood,roof,1)),
                Prefab("Bungalow",()=>Building("Bungalow",9,8,concrete,wood,roof,2))};
            world.commercialBuildings=new[]{
                Prefab("GeneralStore",()=>Building("General store",12,9,brick,tiles,roof,3)),
                Prefab("Clinic",()=>Building("Clinic",12,9,plaster,tiles,roof,2)),
                Prefab("Cafe",()=>Building("Cafe",11,8,concrete,wood,roof,3))};
            world.industrialBuildings=new[]{
                Prefab("Workshop",()=>Building("Workshop",15,10,concrete,tiles,steel,4)),
                Prefab("Warehouse",()=>Building("Warehouse",15,10,brick,tiles,steel,4))};
            world.roadStraight=Prefab("Road",()=>Road(asphalt,concrete,paint,false));
            world.roadIntersection=Prefab("Crossroad",()=>Road(asphalt,concrete,paint,true));
            world.pavedLot=Prefab("ParkingLot",()=>{
                var g=new GameObject("Parking lot");Part(g,"Asphalt",PrimitiveType.Cube,new Vector3(0,.025f,0),new Vector3(23,.05f,17),asphalt,false);
                for(int i=-2;i<=2;i++)Part(g,"Bay stripe",PrimitiveType.Cube,new Vector3(i*4.5f,.055f,0),new Vector3(.10f,.01f,7),paint,false);return g;});
            world.streetLight=Prefab("StreetLight",()=>{
                var g=new GameObject("Street light");Part(g,"Pole",PrimitiveType.Cylinder,new Vector3(0,2.1f,0),new Vector3(.14f,2.1f,.14f),steel);
                Part(g,"Arm",PrimitiveType.Cube,new Vector3(.55f,4.2f,0),new Vector3(1.2f,.15f,.14f),steel,false);
                Part(g,"Lamp",PrimitiveType.Cube,new Vector3(1f,4.1f,0),new Vector3(.5f,.18f,.3f),paint,false);
                var light=new GameObject("Night light");light.transform.SetParent(g.transform,false);light.transform.localPosition=new Vector3(1,4,0);var l=light.AddComponent<Light>();l.type=LightType.Point;l.range=11;l.intensity=2;l.color=new Color(1,.83f,.57f);l.shadows=LightShadows.None;l.enabled=false;light.AddComponent<LocalStreetLight>().lamp=l;return g;});
            world.streetProps=new[]{Prefab("Bench",()=>{var g=new GameObject("Bench");Part(g,"Seat",PrimitiveType.Cube,new Vector3(0,.5f,0),new Vector3(1.6f,.13f,.5f),wood);
                Part(g,"Back",PrimitiveType.Cube,new Vector3(0,.85f,.2f),new Vector3(1.6f,.55f,.13f),wood);
                for(int i=-1;i<=1;i+=2)Part(g,"Leg",PrimitiveType.Cube,new Vector3(i*.65f,.24f,0),new Vector3(.12f,.48f,.4f),steel);return g;})};

            if(!world.tree)world.tree=Prefab("Tree",()=>Tree(wood,leaves));
            if(!world.boulder)world.boulder=Prefab("Boulder",()=>{
                var g=new GameObject("Boulder");Part(g,"Rock",PrimitiveType.Sphere,new Vector3(0,.5f,0),new Vector3(2.2f,1.3f,1.8f),concrete);return g;
            });
            if(!world.supply)world.supply=Prefab("Supply",()=>{
                var g=new GameObject("Supply");Part(g,"Crate",PrimitiveType.Cube,new Vector3(0,.48f,0),new Vector3(1,.95f,.8f),crate);
                Part(g,"Band",PrimitiveType.Cube,new Vector3(0,.5f,0),new Vector3(.19f,1,.85f),steel);g.AddComponent<SupplyPoint>();return g;
            });
            if(!world.trainingTarget)world.trainingTarget=Prefab("TrainingTarget",()=>{
                var g=new GameObject("TrainingTarget");Part(g,"Post",PrimitiveType.Cube,new Vector3(0,.7f,0),new Vector3(.15f,1.4f,.15f),wood);
                Part(g,"Target",PrimitiveType.Cube,new Vector3(0,1.35f,0),new Vector3(.66f,.66f,.13f),crate);g.AddComponent<PracticeTarget>();return g;
            });
            ImportedAssets.ConfigureWorld(world);
            EditorUtility.SetDirty(world);
            var oldPlayer=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Prefabs/Player.prefab");
            if(oldPlayer&&!oldPlayer.GetComponent<BakedMotion>())
            {
                var replacement=Player(jacket,wood);
                try{PrefabUtility.SaveAsPrefabAsset(replacement,Root+"/Prefabs/Player.prefab");}
                finally{UnityEngine.Object.DestroyImmediate(replacement);}
            }
            var player=Prefab("Player",()=>Player(jacket,wood));
            var creationModel=BakedAssets.Preview();
            if(!File.Exists(ScenePath))
            {
                var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                var stream=new GameObject("World Streaming").AddComponent<WorldStreamer>();stream.world=world;
                var mgr=new GameObject("Network Manager");var transport=mgr.AddComponent<UnityTransport>();var net=mgr.AddComponent<NetworkManager>();
                net.NetworkConfig.NetworkTransport=transport;net.NetworkConfig.PlayerPrefab=player;
                net.NetworkConfig.ConnectionApproval=true;net.NetworkConfig.EnableSceneManagement=true;net.NetworkConfig.TickRate=30;
                var sessionObject=new GameObject("Game Session");sessionObject.AddComponent<NetworkObject>();var session=sessionObject.AddComponent<GameSession>();
                session.manager=net;session.transport=transport;
                var camera=new GameObject("Tactical Camera");camera.tag="MainCamera";
                var cam=camera.AddComponent<Camera>();cam.fieldOfView=50;cam.nearClipPlane=.15f;cam.farClipPlane=900;
                cam.cullingMask&=~(1<<31);cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.40f,.51f,.57f);
                camera.AddComponent<AudioListener>();camera.AddComponent<TacticalCamera>();camera.transform.position=new Vector3(0,49,-18);camera.transform.rotation=Quaternion.Euler(53,0,0);
                var light=new GameObject("Sun").AddComponent<Light>();light.type=LightType.Directional;light.shadows=LightShadows.Soft;session.sun=light;
                RenderSettings.sun=light;RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.48f,.5f,.5f);
                RenderSettings.fog=true;RenderSettings.fogMode=FogMode.ExponentialSquared;RenderSettings.fogDensity=.003f;RenderSettings.fogColor=new Color(.40f,.51f,.57f);
                var hud=new GameObject("Survival HUD").AddComponent<SurvivalHud>();hud.session=session;
                hud.creation=hud.gameObject.AddComponent<CreationPreview>();hud.creation.modelPrefab=creationModel;
                EditorSceneManager.SaveScene(scene,ScenePath);
            }
            else
            {
                var scene=EditorSceneManager.OpenScene(ScenePath);
                var existingHud=UnityEngine.Object.FindFirstObjectByType<SurvivalHud>();
                if(existingHud)
                {
                    if(!existingHud.creation)existingHud.creation=existingHud.gameObject.AddComponent<CreationPreview>();
                    existingHud.creation.modelPrefab=creationModel;EditorUtility.SetDirty(existingHud);
                }
                var existingNetwork=UnityEngine.Object.FindFirstObjectByType<NetworkManager>();
                if(existingNetwork){existingNetwork.NetworkConfig.PlayerPrefab=player;EditorUtility.SetDirty(existingNetwork);}
                EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            }
            var scenes=new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s=>s.path==ScenePath);scenes.Insert(0,new EditorBuildSettingsScene(ScenePath,true));EditorBuildSettings.scenes=scenes.ToArray();
            AssetDatabase.SaveAssets();EditorSceneManager.OpenScene(ScenePath);
            Debug.Log("incubationProtocol: Projekt eingerichtet. Play drücken; für Koop einen zweiten Build starten.");
        }
        static void ConfigureUrp()
        {
            // The uploaded Universal 3D project contains an actual editor-authored URP asset.
            var pipeline=AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
            if(!pipeline)throw new InvalidOperationException("URP PC_RPAsset konnte nicht geladen werden.");
            GraphicsSettings.defaultRenderPipeline=pipeline;
            int quality=QualitySettings.GetQualityLevel();
            for(int i=0;i<QualitySettings.names.Length;i++){QualitySettings.SetQualityLevel(i,false);QualitySettings.renderPipeline=pipeline;}
            QualitySettings.SetQualityLevel(quality,false);
        }
        static Material Mat(string name,Color color)
        {
            var path=Root+"/Materials/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(m)return m;
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            if(!shader)throw new InvalidOperationException("URP Lit Shader fehlt.");
            m=new Material(shader){name=name,color=color};m.SetFloat("_Smoothness",.13f);AssetDatabase.CreateAsset(m,path);return m;
        }
        static TerrainLayer Layer(string name,Color color)
        {
            var path=Root+"/Terrain/"+name+".terrainlayer";var layer=AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);if(layer)return layer;
            var texturePath=Root+"/Terrain/"+name+".png";
            if(!File.Exists(texturePath))
            {
                var tex=new Texture2D(32,32,TextureFormat.RGB24,false);var rng=new System.Random(name.Length*71);
                for(int y=0;y<32;y++)for(int x=0;x<32;x++)tex.SetPixel(x,y,color*(.86f+(float)rng.NextDouble()*.24f));
                tex.Apply();File.WriteAllBytes(texturePath,tex.EncodeToPNG());UnityEngine.Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(texturePath);
            }
            layer=new TerrainLayer{diffuseTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath),tileSize=new Vector2(6,6)};
            AssetDatabase.CreateAsset(layer,path);return layer;
        }
        static GameObject Prefab(string name,Func<GameObject> create)
        {
            var path=Root+"/Prefabs/"+name+".prefab";var existing=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(existing)return existing;
            var g=create();var prefab=PrefabUtility.SaveAsPrefabAsset(g,path);UnityEngine.Object.DestroyImmediate(g);
            if(!prefab)throw new InvalidOperationException("Prefab fehlgeschlagen: "+name);
            return prefab;
        }
        static GameObject Part(GameObject parent,string name,PrimitiveType type,Vector3 position,Vector3 scale,Material material,bool collision=true)
        {
            var g=GameObject.CreatePrimitive(type);g.name=name;g.transform.SetParent(parent.transform,false);g.transform.localPosition=position;g.transform.localScale=scale;
            g.GetComponent<Renderer>().sharedMaterial=material;
            if(!collision)UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
            return g;
        }
        static GameObject Tree(Material bark,Material leaf)
        {
            var g=new GameObject("Tree");Part(g,"Trunk",PrimitiveType.Cylinder,new Vector3(0,1.8f,0),new Vector3(.37f,1.8f,.37f),bark);
            var canopy=Part(g,"Crown",PrimitiveType.Sphere,new Vector3(0,4,0),new Vector3(3.2f,3.8f,3.2f),leaf,false);
            var lod=g.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(.017f,g.GetComponentsInChildren<Renderer>())});lod.RecalculateBounds();return g;
        }
        static GameObject Road(Material asphalt,Material sidewalk,Material paint,bool cross)
        {
            var g=new GameObject(cross?"Crossroad":"Road");
            Part(g,"Carriageway",PrimitiveType.Cube,new Vector3(0,.035f,0),new Vector3(10,.07f,30),asphalt,false);
            if(cross){for(int i=-1;i<=1;i+=2)Part(g,"Cross axis",PrimitiveType.Cube,new Vector3(i*10,.035f,0),new Vector3(10,.07f,10),asphalt,false);}
            else{
                for(int i=-1;i<=1;i+=2)Part(g,"Sidewalk",PrimitiveType.Cube,new Vector3(i*5.8f,.065f,0),new Vector3(1.6f,.13f,30),sidewalk,false);
                for(int i=-2;i<=2;i++)Part(g,"Lane dash",PrimitiveType.Cube,new Vector3(0,.076f,i*6),new Vector3(.12f,.01f,2.8f),paint,false);}
            return g;
        }
        static GameObject Building(string name,float w,float d,Material wall,Material floor,Material roof,int type=0)
        {
            var g=new GameObject(name);const float h=2.8f,t=.22f;float door=type==4?3.2f:1.55f;
            void Box(GameObject p,string label,Vector3 pos,Vector3 size,Material mat,bool collision=true)=>Part(p,label,PrimitiveType.Cube,pos,size,mat,collision);
            Box(g,"Foundation floor",new Vector3(0,-.045f,0),new Vector3(w,.20f,d),floor);
            var sides=new GameObject("Walls");sides.transform.SetParent(g.transform,false);
            Box(sides,"Back",new Vector3(0,h/2,d/2),new Vector3(w,h,t),wall);
            for(int sign=-1;sign<=1;sign+=2){
                float x=sign*w/2;float win=1.65f;
                Box(sides,"Side lower",new Vector3(x,.48f,0),new Vector3(t,.96f,d),wall);
                Box(sides,"Side upper",new Vector3(x,2.48f,0),new Vector3(t,.64f,d),wall);
                for(int end=-1;end<=1;end+=2)Box(sides,"Side pier",new Vector3(x,1.56f,end*(d+win)/4),new Vector3(t,1.2f,(d-win)/2),wall);
                // Open window aperture with sill. Thin pane collision keeps the wall solid.
                var pane=Mat("Window",new Color(.30f,.50f,.56f));
                Box(sides,"Window glass",new Vector3(x,1.56f,0),new Vector3(.07f,1.2f,win),pane);
                Box(sides,"Window sill",new Vector3(x,.99f,0),new Vector3(.36f,.10f,win+.16f),floor,false);
            }
            float seg=(w-door)/2;
            Box(sides,"Front left",new Vector3(-(door+seg)/2,h/2,-d/2),new Vector3(seg,h,t),wall);
            Box(sides,"Front right",new Vector3((door+seg)/2,h/2,-d/2),new Vector3(seg,h,t),wall);
            Box(sides,"Door header",new Vector3(0,2.55f,-d/2),new Vector3(door,.5f,t),wall);
            Box(g,"Entrance step",new Vector3(0,.025f,-d/2-.34f),new Vector3(door+.25f,.07f,.75f),floor);
            var top=new GameObject("Roof");top.transform.SetParent(g.transform,false);
            Box(top,"Roof slab",new Vector3(0,h+.15f,0),new Vector3(w+.55f,.3f,d+.55f),roof);
            if(type==1||type==2){
                // Partition with a 1.4m pass-through on its left.
                Box(g,"Room partition",new Vector3(w*.12f,1.4f,.55f),new Vector3(w*.58f,2.8f,.15f),wall);
                Box(g,"Bed base",new Vector3(-w/2+.95f,.25f,d/2-1.2f),new Vector3(1.25f,.5f,2),floor);
                Box(g,"Mattress",new Vector3(-w/2+.95f,.56f,d/2-1.2f),new Vector3(1.2f,.18f,1.85f),Mat("Linen",new Color(.75f,.75f,.66f)));
                Box(g,"Kitchen counter",new Vector3(w/2-.50f,.47f,d/2-1.1f),new Vector3(.65f,.94f,1.8f),floor);
                Box(g,"Table",new Vector3(w/2-1.1f,.76f,-d/2+1.25f),new Vector3(1.1f,.18f,.85f),floor);
            }else if(type==3){
                for(int i=-1;i<=1;i+=2)for(int j=0;j<3;j++)
                    Box(g,"Store shelf",new Vector3(i*w*.28f,.8f,-d*.20f+j*d*.20f),new Vector3(.7f,1.6f,1.2f),floor);
                Box(g,"Counter",new Vector3(w*.30f,.55f,-d*.30f),new Vector3(2,.9f,.65f),floor);
            }else{
                Box(g,"Workbench",new Vector3(w/2-.65f,.45f,d/2-.65f),new Vector3(.9f,.9f,.8f),floor);
                if(type==4)for(int i=0;i<3;i++)Box(g,"Storage rack",new Vector3(-w/2+.8f,.8f,-d/3+i*d/3),new Vector3(1,1.6f,1.6f),floor);
            }
            var visibility=g.AddComponent<RoofVisibility>();visibility.roofRenderers=top.GetComponentsInChildren<Renderer>();visibility.wallRenderers=sides.GetComponentsInChildren<Renderer>();visibility.footprint=new Vector2(w,d);
            return g;
        }
        static GameObject Player(Material jacket,Material skin)
        {
            var g=new GameObject("Player");g.AddComponent<NetworkObject>();
            var nt=g.AddComponent<NetworkTransform>();nt.Interpolate=true;
            var cc=g.AddComponent<CharacterController>();cc.height=1.85f;cc.radius=.36f;cc.center=new Vector3(0,.925f,0);cc.stepOffset=.32f;cc.slopeLimit=50;
            var player=g.AddComponent<PlayerSurvival>();
            var visual=new GameObject("Visual - replace model here");visual.transform.SetParent(g.transform,false);
            BakedAssets.ConfigurePlayer(g,visual.transform);
            return g;
        }
    }
}
