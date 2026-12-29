using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace SurvivalWorld
{
    // One director in the existing scene. All NPC creation, sensing and damage are server-owned.
    [DefaultExecutionOrder(-50)]
    public sealed class ZombieDirector : MonoBehaviour
    {
        public NetworkManager manager;
        public GameObject zombiePrefab;
        [Min(1)] public int perPlayer=8,maximum=16;
        public float spawnMin=14f,spawnMax=28f,despawnDistance=85f,spawnInterval=2.5f;
        readonly List<ZombieAgent> zombies=new();
        readonly List<Vector3> players=new();
        float spawnAt;
        bool registered;
        void Start()
        {
            if(!manager)manager=NetworkManager.Singleton;
            if(!manager||!zombiePrefab){Debug.LogError("ZombieDirector: Netzwerkmanager oder lokales Prefab fehlt.",this);return;}
            if(manager.IsListening){Debug.LogError("ZombieDirector muss vor dem Netzwerkstart registriert werden.",this);return;}
            manager.AddNetworkPrefab(zombiePrefab);
            registered=true;
        }
        void Update()
        {
            if(!registered||!manager||!manager.IsListening||!manager.IsServer||!WorldStreamer.Instance){zombies.Clear();return;}
            players.Clear();
            foreach(var client in manager.ConnectedClientsList)
                if(client.PlayerObject&&client.PlayerObject.TryGetComponent<PlayerSurvival>(out var p)&&p.Health.Value>0&&!p.TestDead.Value)
                    players.Add(p.transform.position);
            for(int i=zombies.Count-1;i>=0;i--)
            {
                var z=zombies[i];
                if(!z||!z.IsSpawned){zombies.RemoveAt(i);continue;}
                bool expired=z.Expired;
                if(expired||Nearest(z.transform.position)>despawnDistance)
                {
                    z.NetworkObject.Despawn(true);zombies.RemoveAt(i);
                    if(expired)spawnAt=Mathf.Max(spawnAt,Time.time+8f);
                }
            }
            if(players.Count==0||zombies.Count>=Mathf.Min(maximum,players.Count*perPlayer)||Time.time<spawnAt)return;
            spawnAt=Time.time+Mathf.Max(.5f,spawnInterval);
            // Prefer a player with fewer zombies nearby; distant co-op players get their own population.
            Vector3 center=players[0];int least=int.MaxValue;
            foreach(var p in players)
            {
                int count=0;foreach(var z in zombies)if(z&&Vector3.Distance(z.transform.position,p)<45f)count++;
                if(count<least){least=count;center=p;}
            }
            if(TrySpawn(center,out var position))
            {
                var instance=Instantiate(zombiePrefab,position,Quaternion.Euler(0,Random.Range(0f,360f),0));
                var z=instance.GetComponent<ZombieAgent>();instance.GetComponent<NetworkObject>().Spawn(true);zombies.Add(z);
            }
        }
        float Nearest(Vector3 p)
        {
            float result=float.PositiveInfinity;foreach(var player in players)result=Mathf.Min(result,Vector3.Distance(player,p));return result;
        }
        bool TrySpawn(Vector3 center,out Vector3 result)
        {
            var stream=WorldStreamer.Instance;var world=stream.world;
            for(int attempt=0;attempt<14;attempt++)
            {
                float angle=Random.Range(0f,Mathf.PI*2f),distance=Random.Range(spawnMin,spawnMax);
                var p=WorldDefinition.Clamp(center+new Vector3(Mathf.Sin(angle)*distance,0,Mathf.Cos(angle)*distance));
                p.y=world.Height(p.x,p.z);
                if(Nearest(p)<spawnMin*.9f)continue;
                var cell=WorldDefinition.Cell(p);
                if(world.HasLake(cell)&&ZombieAgent.Flat(p-(WorldDefinition.Origin(cell)+new Vector3(250,0,250))).magnitude<115f)continue;
                stream.EnsureCell(p);Physics.SyncTransforms();
                // Ground must be terrain, not a roof, vehicle or furniture.
                if(!Physics.Raycast(p+Vector3.up*2f,Vector3.down,out var hit,4f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)||
                    !(hit.collider is TerrainCollider)||hit.normal.y<.72f)continue;
                p=hit.point+Vector3.up*.08f;
                if(Physics.CheckCapsule(p+Vector3.up*.40f,p+Vector3.up*1.43f,.31f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
                result=p;return true;
            }
            result=default;return false;
        }
    }
}
