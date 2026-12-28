using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
namespace SurvivalWorld.Editor
{
    // Native Unity meshes from the same user-supplied GLB geometry used in Animation Lab v9.
    internal static class BakedAssets
    {
        const string Src="Assets/Survival/Source/", Out=ProjectSetup.Root+"/Baked/";
        [Serializable] class Model { public Node[] nodes; public Geometry[] meshes; public Skin[] skins; }
        [Serializable] class Node { public string name; public int parent, mesh, skin; public float[] position,rotation,scale; }
        [Serializable] class Geometry { public float[] vertices,normals,uv,weights; public int[] indices,joints; }
        [Serializable] class Skin { public int[] joints; public float[] bind; }
        static Vector3 V(float[] a,int i=0)=>new(a[i],a[i+1],a[i+2]);
        static Quaternion Q(float[] a)=>new(a[0],a[1],a[2],a[3]);
        static Transform Find(Transform t,string name)=>t.GetComponentsInChildren<Transform>(true).FirstOrDefault(n=>n.name==name);
        static Material MaterialFor(string name,bool neutral=false)
        {
            string key=name+(neutral?"_neutral":"");string p=Out+key+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(p);if(m)return m;
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            if(!shader)throw new Exception("URP Lit fehlt");
            m=new Material(shader){name=key};m.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Src+key+".png"));
            m.SetFloat("_Cull",0);m.SetFloat("_Smoothness",.18f);AssetDatabase.CreateAsset(m,p);return m;
        }
        static GameObject Build(string name,Transform parent)
        {
            var data=JsonUtility.FromJson<Model>(File.ReadAllText(Src+name+".json"));
            var root=new GameObject(name);root.transform.SetParent(parent,false);
            var nodes=data.nodes.Select(n=>new GameObject(n.name).transform).ToArray();
            for(int i=0;i<nodes.Length;i++){
                var n=data.nodes[i];var t=nodes[i];t.SetParent(n.parent<0?root.transform:nodes[n.parent],false);
                t.localPosition=V(n.position);t.localRotation=Q(n.rotation);t.localScale=V(n.scale);
            }
            var mat=MaterialFor(name);
            for(int i=0;i<nodes.Length;i++)
            {
                var n=data.nodes[i];if(n.mesh<0)continue;var g=data.meshes[n.mesh];var t=nodes[i];
                string path=Out+name+"_"+n.mesh+".asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(!mesh)
                {
                    mesh=new Mesh{name=n.name,indexFormat=g.vertices.Length/3>65535?IndexFormat.UInt32:IndexFormat.UInt16};
                    int count=g.vertices.Length/3;var verts=new Vector3[count];var normals=new Vector3[count];var uv=new Vector2[count];
                    for(int j=0;j<count;j++){verts[j]=V(g.vertices,j*3);normals[j]=V(g.normals,j*3);uv[j]=new Vector2(g.uv[j*2],g.uv[j*2+1]);}
                    mesh.vertices=verts;mesh.normals=normals;mesh.uv=uv;mesh.triangles=g.indices;
                    if(n.skin>=0){
                        var skin=data.skins[n.skin];var poses=new Matrix4x4[skin.joints.Length];
                        for(int j=0;j<poses.Length;j++){var m=new Matrix4x4();for(int k=0;k<16;k++)m[k%4,k/4]=skin.bind[j*16+k];poses[j]=m;}
                        mesh.bindposes=poses;var weights=new BoneWeight[count];
                        for(int j=0;j<count;j++){int k=j*4;weights[j]=new BoneWeight{boneIndex0=g.joints[k],boneIndex1=g.joints[k+1],boneIndex2=g.joints[k+2],boneIndex3=g.joints[k+3],weight0=g.weights[k],weight1=g.weights[k+1],weight2=g.weights[k+2],weight3=g.weights[k+3]};}
                        mesh.boneWeights=weights;
                    }
                    mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);
                }
                if(n.skin>=0){
                    var skin=data.skins[n.skin];var r=t.gameObject.AddComponent<SkinnedMeshRenderer>();r.sharedMesh=mesh;r.sharedMaterial=mat;
                    r.bones=skin.joints.Select(j=>nodes[j]).ToArray();r.rootBone=r.bones[0];r.updateWhenOffscreen=true;
                    r.localBounds=new Bounds(Vector3.up,Vector3.one*4); // metre-normalized skeleton
                }else{t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=mat;}
            }
            return root;
        }
        internal static BakedMotion ConfigureModel(GameObject host,Transform visual)
        {
            Directory.CreateDirectory(Out);AssetDatabase.Refresh();
            var poseRoot=new GameObject("Motion root");poseRoot.transform.SetParent(visual,false);
            var model=Build("urban",poseRoot.transform);var cap=Build("cap",visual);cap.transform.localScale=Vector3.one*1.12f;
            var style=visual.gameObject.AddComponent<CharacterAppearance>();
            var down=Find(model.transform,"Torso_HoodieV1_Down");var up=Find(model.transform,"Torso_HoodieV1_Up");var upHood=Find(model.transform,"Torso_HoodieV1_Up_hood");
            var hood=new GameObject("Hood up");hood.transform.SetParent(poseRoot.transform,false);
            up.SetParent(hood.transform,true);upHood.SetParent(hood.transform,true);
            style.hoodDown=down.gameObject;style.hoodUp=hood;style.cap=cap;
            style.hoodRenderers=down.GetComponentsInChildren<Renderer>(true).Concat(hood.GetComponentsInChildren<Renderer>(true)).ToArray();
            style.trousers=Find(model.transform,"Legs_CargoV1").GetComponentsInChildren<Renderer>(true);
            style.capRenderers=cap.GetComponentsInChildren<Renderer>(true);
            style.neutralTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(Src+"urban_neutral.png");style.Apply(0);
            var motion=host.AddComponent<BakedMotion>();motion.visual=visual;motion.poseRoot=poseRoot.transform;motion.model=model.transform;motion.cap=cap.transform;
            // Hide both hood pieces independently instead of moving skinned mesh nodes away from their .01 root.
            // Their world rest transform is preserved by SetParent(..., true).
            motion.manifest=AssetDatabase.LoadAssetAtPath<TextAsset>(Src+"Motion.json");motion.samples=AssetDatabase.LoadAssetAtPath<TextAsset>(Src+"Motion.bytes");
            return motion;
        }
        internal static void ConfigurePlayer(GameObject player,Transform visual)
        {
            var motion=ConfigureModel(player,visual);
            var mount=new GameObject("Weapon mount");mount.transform.SetParent(visual,false);
            var weapons=new WeaponVisual[4];weapons[0]=new WeaponVisual();
            var names=new[]{"Messer","ZC57","MGP7"};
            for(int i=0;i<names.Length;i++){
                var obj=Build(names[i],mount.transform);
                var grip=Find(obj.transform,"Socket_Handle");var muzzle=Find(obj.transform,"Socket_Barrel");var fore=Find(obj.transform,"Socket_Foregrip");
                weapons[i+1]=new WeaponVisual{root=obj,grip=grip?grip:obj.transform,muzzle=muzzle?muzzle:obj.transform,foregrip=fore?fore:obj.transform};obj.SetActive(false);
            }
            var c=player.AddComponent<PlayerCombat>();c.mount=mount.transform;c.weapons=weapons;motion.combat=c;
            string p=Out+"Tracer.mat";c.tracerMaterial=AssetDatabase.LoadAssetAtPath<Material>(p);
            if(!c.tracerMaterial){c.tracerMaterial=new Material(Shader.Find("Universal Render Pipeline/Unlit")){color=new Color(1,.74f,.25f)};AssetDatabase.CreateAsset(c.tracerMaterial,p);}
        }
        internal static GameObject Preview()
        {
            string p=ProjectSetup.Root+"/Prefabs/CreationModel.prefab";var old=AssetDatabase.LoadAssetAtPath<GameObject>(p);if(old)return old;
            var g=new GameObject("Creation Model");try{ConfigureModel(g,g.transform);return PrefabUtility.SaveAsPrefabAsset(g,p);}finally{UnityEngine.Object.DestroyImmediate(g);}
        }
    }
}
