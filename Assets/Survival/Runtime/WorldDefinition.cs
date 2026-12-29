using System;
using UnityEngine;

namespace SurvivalWorld
{
    [CreateAssetMenu(menuName="Survival/World Definition")]
    public sealed class WorldDefinition : ScriptableObject
    {
        public const int CellSize = 500, Count = 32, Resolution = 129;
        public const float Half = 8000, Vertical = 220;
        public int seed = 7219;
        [Range(1,2)] public int loadRadius = 1;
        public TerrainLayer grass, dirt, rock;
        public Material terrainMaterial;
        public GameObject house, shed, tree, boulder, supply, waterSurface;
        public GameObject roadStraight, roadIntersection, pavedLot, streetLight, trainingTarget;
        public GameObject[] residentialBuildings=Array.Empty<GameObject>(), commercialBuildings=Array.Empty<GameObject>(), industrialBuildings=Array.Empty<GameObject>();
        public GameObject[] vehicles=Array.Empty<GameObject>(), streetProps=Array.Empty<GameObject>();
        public ChunkOverride[] overrides = Array.Empty<ChunkOverride>();

        public static Vector2Int Cell(Vector3 p) => new Vector2Int(
            Mathf.Clamp(Mathf.FloorToInt((p.x+Half)/CellSize),0,Count-1),
            Mathf.Clamp(Mathf.FloorToInt((p.z+Half)/CellSize),0,Count-1));
        public static Vector3 Origin(Vector2Int c) => new Vector3(c.x*CellSize-Half,0,c.y*CellSize-Half);
        public static bool Valid(Vector2Int c) => c.x>=0 && c.y>=0 && c.x<Count && c.y<Count;
        public static Vector3 Clamp(Vector3 p) { p.x=Mathf.Clamp(p.x,-Half+2,Half-2); p.z=Mathf.Clamp(p.z,-Half+2,Half-2); return p; }
        public ChunkOverride OverrideFor(Vector2Int c)
        {
            foreach(var o in overrides) if(o && o.cell==c) return o;
            return null;
        }
        public float Height(float x,float z)
        {
            var c=Cell(new Vector3(x,0,z)); var o=OverrideFor(c);
            if(o && o.terrain)
            {
                var origin=Origin(c);
                return o.terrain.GetInterpolatedHeight(Mathf.Clamp01((x-origin.x)/CellSize),Mathf.Clamp01((z-origin.z)/CellSize));
            }
            return BaseHeight(x,z);
        }
        public float BaseHeight(float x,float z)
        {
            float a = Mathf.PerlinNoise(x*.00055f+seed*.013f,z*.00055f+seed*.021f);
            float b = Mathf.PerlinNoise(x*.003f+seed*.031f,z*.003f+seed*.009f);
            float hill=12+90*a*a+14*b;
            float height=UrbanLayout.Flatten(x,z,hill);
            var cell=Cell(new Vector3(x,0,z));
            if(HasLake(cell))
            {
                var center=Origin(cell)+new Vector3(250,0,250);
                var dist=Vector2.Distance(new Vector2(x,z),new Vector2(center.x,center.z));
                height=Mathf.Lerp(12,height,Mathf.SmoothStep(0,1,Mathf.InverseLerp(51,106,dist)));
            }
            return height;
        }
        public bool HasLake(Vector2Int cell)=>Valid(cell)&&!UrbanLayout.IsUrbanChunk(cell)&&cell.x!=15&&cell.x!=16&&cell.y!=15&&cell.y!=16&&(cell.x*17+cell.y*31+seed)%29==0;
        public float Road(float x,float z) => UrbanLayout.RoadDistance(x,z);
        public TerrainData CreateTerrain(Vector2Int c)
        {
            var t=new TerrainData { heightmapResolution=Resolution, size=new Vector3(CellSize,Vertical,CellSize), alphamapResolution=64 };
            var p=Origin(c); var h=new float[Resolution,Resolution];
            for(int z=0;z<Resolution;z++) for(int x=0;x<Resolution;x++)
                h[z,x]=BaseHeight(p.x+x*CellSize/(float)(Resolution-1),p.z+z*CellSize/(float)(Resolution-1))/Vertical;
            t.SetHeights(0,0,h);
            if(grass && dirt && rock)
            {
                t.terrainLayers=new[]{grass,dirt,rock}; var s=new float[64,64,3];
                for(int z=0;z<64;z++) for(int x=0;x<64;x++)
                {
                    float u=x/63f,v=z/63f; float r=Mathf.SmoothStep(0,1,Mathf.InverseLerp(18,45,t.GetSteepness(u,v)));
                    float road=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(4,13,Road(p.x+u*CellSize,p.z+v*CellSize)));
                    s[z,x,0]=(1-road)*(1-r); s[z,x,1]=road; s[z,x,2]=(1-road)*r;
                }
                t.SetAlphamaps(0,0,s);
            }
            return t;
        }
        public void Populate(Vector2Int c, Transform parent)
        {
            var o=OverrideFor(c);
            if(o && o.replaceObjects)
            {
                if(o.objects) Instantiate(o.objects,parent,false);
                return;
            }
            var p=Origin(c);
            var rng=new System.Random(unchecked(seed*397+c.x*73856093+c.y*19349663));
            for(int i=0;i<65;i++)
            {
                float x=p.x+12+(float)rng.NextDouble()*476,z=p.z+12+(float)rng.NextDouble()*476;
                if(Road(x,z)<16 || UrbanLayout.IsUrban(x,z,24)) continue;
                if(HasLake(c)&&new Vector2(x-p.x-250,z-p.z-250).magnitude<115)continue;
                float density=Mathf.PerlinNoise(x*.004f+seed*.01f,z*.004f);
                if(density<.35f && i%4!=0) continue;
                Place(i%15==0?boulder:tree,x,z,rng.Next(360),parent,.8f+(float)rng.NextDouble()*.5f);
            }
            if(HasLake(c)&&waterSurface)
            {
                GameObject lake;
#if UNITY_EDITOR
                if(!Application.isPlaying && UnityEditor.PrefabUtility.IsPartOfPrefabAsset(waterSurface)) lake=(GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(waterSurface,parent);
                else
#endif
                lake=Instantiate(waterSurface,parent);
                lake.transform.position=p+new Vector3(250,20,250);
            }
            UrbanLayout.Populate(this,c,parent);
            if(!UrbanLayout.IsUrbanChunk(c)&&!HasLake(c))
            {
                // A supply stop per wilderness chunk, plus roadside caches on the main road.
                float x=p.x+150,z=p.z+150;
                if((c.x*17+c.y*31)%13==0)Place(shed,x,z,0,parent);
                PlaceSupply(x+7,z,parent,2,4,1);
                if(c.x==16)for(int dz=70;dz<500;dz+=180)PlaceSupply(138,p.z+dz,parent,2,3,1);
            }
        }
        public GameObject Place(GameObject prefab,float x,float z,float yaw,Transform parent,float scale=1,float lift=0)
            {
                if(!prefab) return null;
                GameObject obj;
#if UNITY_EDITOR
                if(!Application.isPlaying && UnityEditor.PrefabUtility.IsPartOfPrefabAsset(prefab))
                {
                    obj=(GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab,parent);
                    obj.transform.SetPositionAndRotation(new Vector3(x,Height(x,z)+lift,z),Quaternion.Euler(0,yaw,0));
                }
                else
#endif
                    obj=Instantiate(prefab,new Vector3(x,Height(x,z)+lift,z),Quaternion.Euler(0,yaw,0),parent);
                obj.transform.localScale*=scale;
                return obj;
            }
        public void PlaceSupply(float x,float z,Transform parent,int food,int water,int scrap=0,float scale=1,float lift=0)
        {
            var obj=Place(supply,x,z,0,parent,scale,lift);
            if(obj&&obj.TryGetComponent<SupplyPoint>(out var point))
            {point.food=food;point.water=water;point.scrap=scrap;}
        }
        public Vector3 Spawn(int slot) { float x=slot==0?133:136; return new Vector3(x,Height(x,196)+.08f,196); }
    }
}
