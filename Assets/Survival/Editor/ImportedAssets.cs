using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SurvivalWorld.Editor
{
    internal static class ImportedAssets
    {
        const string Alstra="Assets/ALSTRA INFINITE/";
        const string Urban=Alstra+"PolyMate Starter/Urban Man/Prefabs/";
        const string Character=Urban+"UrbanManV1.prefab";
        const string Guns=Alstra+"PolyPack Starter/Shooter Essentials/Prefab/";
        const string Cars=Alstra+"Vehicles LowPoly/Prefabs/Version 1.2/";
        const string Folder=ProjectSetup.Root+"/Prefabs/Imported";
        internal static void ConvertMaterials()
        {
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            if(!shader)throw new InvalidOperationException("URP Lit Shader nicht gefunden.");
            int converted=0;
            foreach(string id in AssetDatabase.FindAssets("t:Material",new[]{Alstra.TrimEnd('/')}))
            {
                string path=AssetDatabase.GUIDToAssetPath(id);
                if(!path.EndsWith(".mat",StringComparison.OrdinalIgnoreCase))continue;
                var m=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(!m || (m.shader && m.shader.name.StartsWith("Universal Render Pipeline/")))continue;
                // Both packs use one opaque atlas and a base colour; keep GUIDs and texture references.
                var tex=m.HasProperty("_MainTex")?m.GetTexture("_MainTex"):null;
                var scale=m.HasProperty("_MainTex")?m.GetTextureScale("_MainTex"):Vector2.one;
                var offset=m.HasProperty("_MainTex")?m.GetTextureOffset("_MainTex"):Vector2.zero;
                var color=m.HasProperty("_Color")?m.GetColor("_Color"):Color.white;
                var smooth=m.HasProperty("_Glossiness")?m.GetFloat("_Glossiness"):.12f;
                m.shader=shader;m.SetTexture("_BaseMap",tex);m.SetTextureScale("_BaseMap",scale);m.SetTextureOffset("_BaseMap",offset);
                m.SetColor("_BaseColor",color);m.SetFloat("_Metallic",0);m.SetFloat("_Smoothness",smooth);
                m.SetFloat("_Surface",0);m.SetFloat("_AlphaClip",0);m.SetFloat("_ZWrite",1);m.renderQueue=-1;
                EditorUtility.SetDirty(m);converted++;
            }
            AssetDatabase.SaveAssets();Debug.Log("incubationProtocol: "+converted+" Material-Assets auf URP umgestellt.");
        }
        static GameObject Source(string path)
        {
            var src=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(!src)throw new FileNotFoundException("Asset fehlt: "+path);
            return src;
        }
        static GameObject Child(string path,Transform parent)
        {
            var obj=(GameObject)PrefabUtility.InstantiatePrefab(Source(path),parent);
            obj.transform.localPosition=Vector3.zero;obj.transform.localRotation=Quaternion.identity;obj.transform.localScale=Vector3.one;
            // Collisions are provided by the game wrapper; no moving physics on static props.
            foreach(var c in obj.GetComponentsInChildren<Collider>(true))UnityEngine.Object.DestroyImmediate(c);
            foreach(var b in obj.GetComponentsInChildren<Rigidbody>(true))UnityEngine.Object.DestroyImmediate(b);
            return obj;
        }
        static Bounds BoundsOf(GameObject g)
        {
            var rs=g.GetComponentsInChildren<Renderer>(true);
            if(rs.Length==0)throw new InvalidOperationException(g.name+" besitzt keinen Renderer.");
            Bounds b=rs[0].bounds;foreach(var r in rs)if(r.enabled)b.Encapsulate(r.bounds);return b;
        }
        static GameObject Wrap(string id,string source,Vector2 size,bool flat=false,bool solid=true,bool car=false,bool tree=false)
        {
            if(!Directory.Exists(Folder)){Directory.CreateDirectory(Folder);AssetDatabase.Refresh();}
            string path=Folder+"/"+id+".prefab";var old=AssetDatabase.LoadAssetAtPath<GameObject>(path);if(old)return old;
            var root=new GameObject(id);
            try
            {
                var obj=Child(source,root.transform);
                var b=BoundsOf(obj);
                // Vehicles are much smaller than the city kit and exported along their long axis.
                if(car && b.size.x>b.size.z)obj.transform.localRotation=Quaternion.Euler(0,90,0);
                b=BoundsOf(obj);
                if(flat)
                    obj.transform.localScale=new Vector3(size.x/Mathf.Max(.001f,b.size.x),1,size.y/Mathf.Max(.001f,b.size.z));
                else
                {
                    float scale=Mathf.Min(size.x/Mathf.Max(.001f,b.size.x),size.y/Mathf.Max(.001f,b.size.z));
                    obj.transform.localScale*=scale;
                    if(car)
                    {
                        float h=id.Contains("Ambulance")?2.45f:id.Contains("Minivan")?2.05f:id.Contains("Pickup")?1.95f:id.Contains("Suv")?1.85f:id.Contains("MuscleCar")?1.45f:1.55f;
                        var carScale=obj.transform.localScale;carScale.y*=h/Mathf.Max(.001f,BoundsOf(obj).size.y);obj.transform.localScale=carScale;
                    }
                }
                b=BoundsOf(obj);obj.transform.localPosition-=new Vector3(b.center.x,b.min.y,b.center.z);
                b=BoundsOf(obj);
                if(solid && flat)
                {
                    // Exact static road/sidewalk mesh, so players do not float at kerb height.
                    foreach(var mesh in obj.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if(!mesh.sharedMesh)continue;
                        var c=mesh.gameObject.AddComponent<MeshCollider>();c.sharedMesh=mesh.sharedMesh;
                    }
                }
                else if(solid)
                {
                    var collider=root.AddComponent<BoxCollider>();collider.center=b.center;collider.size=new Vector3(Mathf.Max(.06f,b.size.x),Mathf.Max(.04f,b.size.y),Mathf.Max(.06f,b.size.z));
                    if(tree){collider.center=new Vector3(0,b.size.y*.32f,0);collider.size=new Vector3(.48f,b.size.y*.64f,.48f);}
                }
                if(id=="Supply_AmmoCase")
                {
                    root.AddComponent<SupplyPoint>();
                    var marker=GameObject.CreatePrimitive(PrimitiveType.Sphere);marker.name="Supply marker";marker.transform.SetParent(root.transform,false);
                    marker.transform.localPosition=new Vector3(0,b.max.y+.18f,0);marker.transform.localScale=Vector3.one*.16f;
                    UnityEngine.Object.DestroyImmediate(marker.GetComponent<Collider>());
                    marker.GetComponent<Renderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.Root+"/Materials/Supply.mat");
                }
                if(id=="Streetlight")
                {
                    var lamp=new GameObject("Local night light");lamp.transform.SetParent(root.transform,false);
                    lamp.transform.localPosition=new Vector3(0,b.max.y-.15f,0);var light=lamp.AddComponent<Light>();
                    light.type=LightType.Point;light.color=new Color(1,.82f,.58f);light.range=15;light.intensity=2.2f;light.shadows=LightShadows.None;light.enabled=false;
                    var night=lamp.AddComponent<LocalStreetLight>();night.lamp=light;
                }
                if(tree || car)
                {
                    var lod=root.AddComponent<LODGroup>();lod.SetLODs(new[]{new LOD(tree ? .012f : .009f,root.GetComponentsInChildren<Renderer>())});lod.RecalculateBounds();
                }
                var prefab=PrefabUtility.SaveAsPrefabAsset(root,path);
                if(!prefab)throw new InvalidOperationException("Prefab nicht gespeichert: "+path);
                return prefab;
            }
            finally{UnityEngine.Object.DestroyImmediate(root);}
        }
        static GameObject Vehicle(string name,float length)=>Wrap("Vehicle_"+name,Cars+name+".prefab",new Vector2(2.65f,length),car:true);
        internal static void ConfigureWorld(WorldDefinition w)
        {
            if(w.vehicles.Length==0)w.vehicles=new[]{
                Vehicle("SwiftoV1",4.0f),Vehicle("MuscleCarV1",4.9f),Vehicle("MinivanV1",5.2f),
                Vehicle("PickupV1",5.7f),Vehicle("SuvV1",4.7f),Vehicle("Ambulance-Truck",6.2f)};
            EditorUtility.SetDirty(w);
        }
    }
}
