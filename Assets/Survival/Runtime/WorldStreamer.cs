using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
namespace SurvivalWorld
{
    public sealed class WorldStreamer : MonoBehaviour
    {
        public static WorldStreamer Instance { get; private set; }
        public WorldDefinition world;
        sealed class Loaded { public GameObject root; public Terrain terrain; public TerrainData data; public bool ownsData; public float lastWanted; public RoofVisibility[] buildings; }
        sealed class Retired { public TerrainData data; public int frame; }
        readonly Dictionary<Vector2Int,Loaded> live=new();
        readonly HashSet<Vector2Int> wanted=new();
        readonly List<Vector2Int> pending=new(),remove=new();
        readonly List<Vector3> focus=new();
        readonly List<Retired> retired=new();
        float nextTick;
        const float Grace=8, Tick=.30f;
        public int LoadedCount=>live.Count;
        public bool IsLoaded(Vector2Int cell)=>live.ContainsKey(cell);
        public bool TryCrowdHeight(Vector3 position,out float height)
        {
            height=0;
            if(!live.TryGetValue(WorldDefinition.Cell(position),out var chunk)||!chunk.terrain)return false;
            height=chunk.terrain.SampleHeight(position)+chunk.terrain.transform.position.y;
            return true;
        }
        public void CollectBuildings(List<RoofVisibility> result)
        {
            foreach(var chunk in live.Values)
                if(chunk.buildings!=null)foreach(var building in chunk.buildings)if(building)result.Add(building);
        }
        void Awake(){Instance=this;}
        void OnDestroy()
        {
            if(Instance==this)Instance=null;
            foreach(var l in live.Values){if(l.terrain){l.terrain.allowAutoConnect=false;l.terrain.SetNeighbors(null,null,null,null);var col=l.terrain.GetComponent<TerrainCollider>();if(col)col.terrainData=null;l.terrain.terrainData=null;}if(l.ownsData&&l.data)Destroy(l.data);}
            foreach(var r in retired)if(r.data)Destroy(r.data);
            live.Clear();retired.Clear();
        }
        public void EnsureAt(Vector3 pos){EnsureCell(pos);} // No synchronous 3x3 burst during connection approval.
        void AddArea(Vector3 pos)
        {
            var c=WorldDefinition.Cell(pos);focus.Add(pos);
            for(int z=-world.loadRadius;z<=world.loadRadius;z++)for(int x=-world.loadRadius;x<=world.loadRadius;x++)
            {var key=c+new Vector2Int(x,z);if(WorldDefinition.Valid(key))wanted.Add(key);}
        }
        void Update()
        {
            // Wait two frames after the terrain/collider GameObject is destroyed before freeing native TerrainData.
            for(int i=retired.Count-1;i>=0;i--)if(Time.frameCount>=retired[i].frame){if(retired[i].data)Destroy(retired[i].data);retired.RemoveAt(i);}
            if(!world||Time.unscaledTime<nextTick)return;nextTick=Time.unscaledTime+Tick;
            wanted.Clear();focus.Clear();var n=NetworkManager.Singleton;
            if(n&&n.IsListening&&n.IsServer){foreach(var c in n.ConnectedClientsList)if(c.PlayerObject)AddArea(c.PlayerObject.transform.position);}
            else if(n&&n.IsListening&&n.LocalClient?.PlayerObject)AddArea(n.LocalClient.PlayerObject.transform.position);
            if(focus.Count==0){EnsureCell(world.Spawn(0));return;} // menu only needs the start tile
            pending.Clear();remove.Clear();float now=Time.unscaledTime;
            foreach(var key in wanted){if(live.TryGetValue(key,out var l))l.lastWanted=now;else pending.Add(key);}
            foreach(var pair in live)if(!wanted.Contains(pair.Key)&&now-pair.Value.lastWanted>Grace)remove.Add(pair.Key);
            if(remove.Count>0){remove.Sort((a,b)=>Distance(b).CompareTo(Distance(a)));Unload(remove[0]);}
            else if(pending.Count>0){pending.Sort((a,b)=>Distance(a).CompareTo(Distance(b)));Load(pending[0]);LinkNeighbors();}
        }
        float Distance(Vector2Int key)
        {
            var p=WorldDefinition.Origin(key)+new Vector3(250,0,250);float d=float.PositiveInfinity;
            foreach(var f in focus)d=Mathf.Min(d,(f-p).sqrMagnitude);return d;
        }
        public void EnsureCell(Vector3 pos)
        {
            if(!world)return;var c=WorldDefinition.Cell(pos);
            if(live.TryGetValue(c,out var l)){l.lastWanted=Time.unscaledTime;return;}
            Load(c);LinkNeighbors();
        }
        void Load(Vector2Int key)
        {
            if(!WorldDefinition.Valid(key)||live.ContainsKey(key))return;
            var root=new GameObject($"Chunk {key.x:D2}-{key.y:D2}");root.transform.SetParent(transform,false);root.transform.position=WorldDefinition.Origin(key);
            var o=world.OverrideFor(key);bool owns=!(o&&o.terrain);var data=owns?world.CreateTerrain(key):o.terrain;
            var obj=Terrain.CreateTerrainGameObject(data);obj.transform.SetParent(root.transform,false);
            var terrain=obj.GetComponent<Terrain>();terrain.allowAutoConnect=false;terrain.drawInstanced=false;
            if(world.terrainMaterial)terrain.materialTemplate=world.terrainMaterial;
            terrain.heightmapPixelError=12;terrain.basemapDistance=200;
            world.Populate(key,root.transform);live.Add(key,new Loaded{root=root,terrain=terrain,data=data,ownsData=owns,lastWanted=Time.unscaledTime,buildings=root.GetComponentsInChildren<RoofVisibility>(false)});
        }
        void Unload(Vector2Int key)
        {
            var l=live[key];live.Remove(key);
            l.terrain.SetNeighbors(null,null,null,null);LinkNeighbors();
            var col=l.terrain.GetComponent<TerrainCollider>();if(col){col.enabled=false;col.terrainData=null;}
            l.terrain.enabled=false;l.terrain.terrainData=null;l.root.SetActive(false);Destroy(l.root);
            if(l.ownsData)retired.Add(new Retired{data=l.data,frame=Time.frameCount+2});
        }
        Terrain At(Vector2Int c)=>live.TryGetValue(c,out var l)?l.terrain:null;
        void LinkNeighbors()
        {
            foreach(var pair in live){var c=pair.Key;pair.Value.terrain.SetNeighbors(At(c+Vector2Int.left),At(c+Vector2Int.up),At(c+Vector2Int.right),At(c+Vector2Int.down));}
        }
    }
}
