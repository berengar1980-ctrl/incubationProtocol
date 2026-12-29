using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace SurvivalWorld
{
    // Deterministic, dormant population slots. Only nearby zombies become networked agents.
    [DefaultExecutionOrder(-50)]
    public sealed class ZombieDirector : MonoBehaviour
    {
        public const float DefaultViewRadius=80f;
        public const string ResourcePath="Incubation/Zombie";
        public static ZombieDirector Instance {get;private set;}
        public NetworkManager manager;
        public GameObject zombiePrefab;
        [Header("Population / streaming")]
        [Range(30,150)] public float viewRadius=DefaultViewRadius;
        [Min(1)] public int populationPerPlayer=28,populationMaximum=56;
        public float minSpawnDistance=7f;
        [Header("Gunshot attraction")]
        [Min(100)] public float gunshotRadius=250f;
        [Min(56)] public int gunshotPopulationMaximum=192;
        const float Grid=22f,Tick=.40f,ActivationBuffer=6f,RetireBuffer=15f,GunshotActivationSeconds=45f;
        const int SpawnBudget=12;
        public float ViewRadius=>viewRadius;
        public string Status {get;private set;}="Initialisierung";
        public int LocalCount {get;private set;}
        public int ActiveCount { get {int count=0;foreach(var record in active)if(record.agent&&!record.agent.Dead)count++;return count;} }
        bool registered,wasListening;
        float nextTick;
        sealed class Record
        {
            public Vector3 anchor,corpsePosition;
            public Quaternion corpseRotation;
            public float health=65;
            public bool runner,dead;
            public int deathClip=-1,heardShot;
            public ZombieAgent agent;
        }
        sealed class Gunshot {public Vector3 origin;public int sequence;public float expiry;}
        readonly List<Gunshot> gunshots=new();
        readonly List<Record> corpses=new();
        int shotSequence;
        public void ReportGunshot(Vector3 origin)
        {
            if(!registered||!manager||!manager.IsServer||!manager.IsListening)return;
            // Burst fire refreshes a nearby event rather than allocating one per round.
            for(int i=gunshots.Count-1;i>=0;i--)
                if(Distance(gunshots[i].origin,origin)<5f)gunshots.RemoveAt(i);
            if(gunshots.Count>=24)gunshots.RemoveAt(0);
            var shot=new Gunshot{origin=origin,sequence=++shotSequence,expiry=Time.time+GunshotActivationSeconds};
            gunshots.Add(shot);
            foreach(var record in active)
                if(record.agent&&!record.agent.Dead&&Distance(record.agent.transform.position,origin)<=gunshotRadius)
                    Notify(record,shot);
        }
        void Notify(Record record,Gunshot shot)
        {
            if(shot==null||shot.sequence<=record.heardShot||!record.agent||record.agent.Dead)return;
            record.agent.HearGunshot(shot.origin,shot.sequence);record.heardShot=shot.sequence;
        }
        Gunshot LatestShot(Vector3 p)
        {
            for(int i=gunshots.Count-1;i>=0;i--)
                if(Time.time<=gunshots[i].expiry&&Distance(p,gunshots[i].origin)<=gunshotRadius)return gunshots[i];
            return null;
        }
        bool Eligible(Vector3 p)=>Nearest(p)<=viewRadius+ActivationBuffer||LatestShot(p)!=null;
        struct Candidate {public string key;public Vector3 center;public RoofVisibility house;public int seed,slot;public float score;}
        readonly Dictionary<string,Record> records=new();
        readonly List<Record> active=new();
        readonly List<Vector3> players=new();
        readonly List<RoofVisibility> houses=new();
        readonly List<Candidate> candidates=new();
        readonly HashSet<string> candidateKeys=new();
        readonly HashSet<Vector2Int> outdoorCells=new();
        readonly Dictionary<string,float> retryAfter=new();
        int blocked;

        void Awake(){Instance=this;}
        void OnDestroy(){if(Instance==this)Instance=null;}
        // Called before networking starts, including when an older local scene has no director.
        public static ZombieDirector Ensure(NetworkManager net)
        {
            var d=Instance?Instance:FindFirstObjectByType<ZombieDirector>();
            if(!d)d=new GameObject("Zombie Director (automatic)").AddComponent<ZombieDirector>();
            d.manager=net;
            if(!d.zombiePrefab)d.zombiePrefab=Resources.Load<GameObject>(ResourcePath);
#if UNITY_EDITOR
            if(!d.zombiePrefab)d.zombiePrefab=UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Survival/Generated/Zombies/Zombie.prefab");
#endif
            d.Register();return d;
        }
        void Start(){Register();}
        void Register()
        {
            if(registered)return;
            if(!manager)manager=NetworkManager.Singleton;
            if(!zombiePrefab)zombiePrefab=Resources.Load<GameObject>(ResourcePath);
            if(!manager||!zombiePrefab)
            {
                Status="Zombie-Prefab fehlt. Play stoppen → Survival > Zombies einrichten → Zombie_Lokalpaket.zip wählen.";
                Debug.LogWarning("ZombieDirector: "+Status,this);return;
            }
            if(manager.IsListening){Status="Zombie-Registrierung zu spät – Spiel neu starten";Debug.LogError(Status,this);return;}
            if(!zombiePrefab.GetComponent<NetworkObject>()||!zombiePrefab.GetComponent<ZombieAgent>()||!zombiePrefab.GetComponent<ZombieMotion>())
            {Status="Zombie-Prefab unvollständig – Setup erneut ausführen";Debug.LogError(Status,this);return;}
            try{manager.AddNetworkPrefab(zombiePrefab);}catch(System.Exception e){Status="Zombie-Registrierung fehlgeschlagen: "+e.Message;Debug.LogException(e,this);return;}
            registered=true;Status="Bereit";
            Debug.Log("ZombieDirector: Prefab registriert; Sicht-/Netzwerkradius "+viewRadius+" m.",this);
        }
        static float Distance(Vector3 a,Vector3 b)=>ZombieAgent.Flat(a-b).magnitude;
        float Nearest(Vector3 p)
        {
            float result=float.PositiveInfinity;foreach(var player in players)result=Mathf.Min(result,Distance(player,p));return result;
        }
        public bool NearLivingPlayer(Vector3 position)=>Nearest(position)<=viewRadius+ActivationBuffer;
        // The procedural buildings all have a known front opening. Route investigations via
        // the opening instead of trying to push through the nearest solid exterior wall.
        public Vector3 InvestigationWaypoint(Vector3 from,Vector3 goal)
        {
            RoofVisibility source=null,destination=null;
            foreach(var house in houses)
            {
                if(!house)continue;
                if(Contains(house,from))source=house;
                if(Contains(house,goal))destination=house;
                if(source&&destination)break;
            }
            if(source&&source!=destination)
            {
                var t=source.transform;var v=t.InverseTransformPoint(from);
                float depth=source.footprint.y*.5f;
                if(t.Find("Room partition")&&v.z>.75f&&v.x>-source.footprint.x*.26f)
                    return t.TransformPoint(new Vector3(-source.footprint.x*.32f,0,1.05f));
                if(t.Find("Room partition")&&v.z>=.1f&&v.x<-source.footprint.x*.23f)
                    return t.TransformPoint(new Vector3(-source.footprint.x*.32f,0,-.55f));
                if(v.z>-depth+1.15f||Mathf.Abs(v.x)>.50f)
                    return t.TransformPoint(new Vector3(0,0,-depth+.8f));
                return t.TransformPoint(new Vector3(0,0,-depth-1.1f));
            }
            if(!source&&destination)
            {
                var t=destination.transform;float depth=destination.footprint.y*.5f;
                var entry=t.TransformPoint(new Vector3(0,0,-depth-1f));
                var v=t.InverseTransformPoint(from);float width=destination.footprint.x*.5f;
                if(v.z>depth+.15f&&Mathf.Abs(v.x)<width+1f)
                    return t.TransformPoint(new Vector3((v.x<0?-1:1)*(width+1.15f),0,depth+1f));
                if(v.z>-depth-.8f&&Mathf.Abs(v.x)>width+.15f)
                    return t.TransformPoint(new Vector3((v.x<0?-1:1)*(width+1.15f),0,-depth-1.15f));
                if(Distance(from,entry)>.65f&&!(v.z>-depth-1.6f&&v.z<-depth+.15f&&Mathf.Abs(v.x)<.6f))return entry;
                return t.TransformPoint(new Vector3(0,0,-depth+.9f));
            }
            return goal;
        }
        static bool Contains(RoofVisibility house,Vector3 position)
        {
            var v=house.transform.InverseTransformPoint(position);
            return Mathf.Abs(v.x)<house.footprint.x*.5f+.15f&&Mathf.Abs(v.z)<house.footprint.y*.5f+.15f;
        }
        bool PlayerInRange(ulong clientId,Vector3 position)
        {
            if(clientId==NetworkManager.ServerClientId)return true; // host/server must retain its authoritative instances
            return manager.ConnectedClients.TryGetValue(clientId,out var client)&&client.PlayerObject&&
                Distance(client.PlayerObject.transform.position,position)<=viewRadius;
        }
        void RefreshObservers(ZombieAgent agent)
        {
            var obj=agent.NetworkObject;
            foreach(var client in manager.ConnectedClientsList)
            {
                if(client.ClientId==NetworkManager.ServerClientId)continue;
                bool visible=PlayerInRange(client.ClientId,agent.transform.position);
                bool observed=obj.IsNetworkVisibleTo(client.ClientId);
                if(visible&&!observed)obj.NetworkShow(client.ClientId);
                else if(!visible&&observed)obj.NetworkHide(client.ClientId);
            }
        }
        void Update()
        {
            if(!registered||!manager)return;
            if(!manager.IsListening)
            {
                if(wasListening){records.Clear();active.Clear();corpses.Clear();gunshots.Clear();shotSequence=0;retryAfter.Clear();wasListening=false;LocalCount=0;Status="Bereit";}
                return;
            }
            wasListening=true;
            if(Time.unscaledTime<nextTick)return;nextTick=Time.unscaledTime+Tick;
            var local=manager.LocalClient?.PlayerObject;
            LocalCount=0;
            if(local)
                foreach(var agent in FindObjectsByType<ZombieAgent>(FindObjectsSortMode.None))
                    if(agent.IsSpawned&&!agent.Dead&&Distance(local.transform.position,agent.transform.position)<=viewRadius)LocalCount++;
            if(!manager.IsServer){Status="Verbunden";return;}
            var stream=WorldStreamer.Instance;
            if(!stream||!stream.world){Status="Welt wird geladen";return;}
            players.Clear();
            foreach(var client in manager.ConnectedClientsList)
                if(client.PlayerObject&&client.PlayerObject.TryGetComponent<PlayerSurvival>(out var p)&&!p.IsDead)
                    players.Add(p.transform.position);

            gunshots.RemoveAll(g=>Time.time>g.expiry||Nearest(g.origin)>gunshotRadius+RetireBuffer);
            int living=0;
            // Dead bodies remain networked while nearby, independent of the live AI budget.
            for(int i=active.Count-1;i>=0;i--)
            {
                var record=active[i];var agent=record.agent;
                if(!agent||!agent.IsSpawned)
                {record.agent=null;active.RemoveAt(i);continue;}
                if(agent.Dead&&!record.dead)
                {
                    record.dead=true;record.health=0;
                    record.corpsePosition=agent.transform.position;record.corpseRotation=agent.transform.rotation;
                    record.deathClip=agent.Pose.Value;
                    if(!agent.Lost)corpses.Add(record);
                }
                float distance=Nearest(agent.transform.position);
                bool distant=distance>viewRadius+RetireBuffer;
                bool keepInvestigator=!agent.Dead&&agent.InvestigatingGunshot&&distance<=gunshotRadius+RetireBuffer+30f;
                if(agent.Lost||(distant&&!keepInvestigator))
                {
                    record.health=agent.Health.Value;record.runner=agent.Runner.Value;
                    agent.NetworkObject.Despawn(true);record.agent=null;active.RemoveAt(i);continue;
                }
                if(!agent.Dead){living++;Notify(record,LatestShot(agent.transform.position));}
                RefreshObservers(agent);
            }
            if(players.Count==0){Status="Warte auf lebende Spieler";return;}

            // Stream the exact death location and frozen pose back in if the player returns.
            // No timed corpse removal, and killed slots never generate living zombies again this session.
            int restored=0;
            foreach(var record in corpses)
            {
                if(record.agent||Nearest(record.corpsePosition)>viewRadius+ActivationBuffer)continue;
                if(restored>=SpawnBudget)break;
                if(!stream.IsLoaded(WorldDefinition.Cell(record.corpsePosition)))stream.EnsureCell(record.corpsePosition);
                if(SpawnRecord(record,record.corpsePosition,record.corpseRotation))restored++;
                else if(!registered)return;
            }

            BuildCandidates(stream);Physics.SyncTransforms();
            int normalCap=Mathf.Min(populationMaximum,players.Count*populationPerPlayer),spawned=0;
            int attractionCap=Mathf.Max(normalCap,gunshotPopulationMaximum);
            blocked=0;
            foreach(var candidate in candidates)
            {
                if(spawned>=SpawnBudget||living>=attractionCap)break;
                var shot=LatestShot(candidate.center);
                bool nearby=Nearest(candidate.center)<=viewRadius+ActivationBuffer+10f;
                if(!nearby&&shot==null)continue;
                if(living>=normalCap&&shot==null)continue;
                if(records.TryGetValue(candidate.key,out var record)&&(record.dead||record.agent))continue;
                if(!nearby&&record!=null&&shot!=null&&record.heardShot>=shot.sequence)continue;
                if(retryAfter.TryGetValue(candidate.key,out float retry)&&Time.time<retry){blocked++;continue;}
                Vector3 position;
                var rng=new System.Random(candidate.seed);
                if(record!=null)
                {
                    position=record.anchor;
                    if(!TryGround(stream,position,candidate.house,out position)){blocked++;retryAfter[candidate.key]=Time.time+3f;continue;}
                }
                else
                {
                    if(!FindPosition(stream,candidate,rng,out position)){blocked++;retryAfter[candidate.key]=Time.time+3f;continue;}
                    record=new Record{anchor=position,runner=rng.NextDouble()<.35};records.Add(candidate.key,record);
                }
                float playerDistance=Nearest(position);
                shot=LatestShot(position);
                if(playerDistance<minSpawnDistance||!Eligible(position))continue;
                if(playerDistance>viewRadius+ActivationBuffer&&shot!=null&&record.heardShot>=shot.sequence)continue;
                if(living>=normalCap&&shot==null)continue;
                if(Occupied(position)){blocked++;retryAfter[candidate.key]=Time.time+3f;continue;}
                if(!SpawnRecord(record,position,Quaternion.Euler(0,(float)rng.NextDouble()*360f,0)))
                {
                    if(!registered)return;
                    blocked++;retryAfter[candidate.key]=Time.time+3f;continue;
                }
                retryAfter.Remove(candidate.key);Notify(record,shot);living++;spawned++;
            }
            Status=$"Aktiv {living}/{(gunshots.Count>0?attractionCap:normalCap)} · Leichen {corpses.Count} · Kandidaten {candidates.Count} · blockiert {blocked}";
        }
        bool SpawnRecord(Record record,Vector3 position,Quaternion rotation)
        {
            var instance=Instantiate(zombiePrefab,position,rotation);
            var agent=instance.GetComponent<ZombieAgent>();
            if(!agent.motion||!agent.motion.Ready)
            {Destroy(instance);Status="Zombie-Animationen fehlen oder sind ungültig – Setup erneut ausführen";Debug.LogError(Status,this);registered=false;return false;}
            agent.ConfigurePopulation(record.health,record.runner,record.deathClip);
            var networkObject=instance.GetComponent<NetworkObject>();
            networkObject.CheckObjectVisibility=id=>PlayerInRange(id,instance.transform.position);
            try{networkObject.Spawn(true);}catch(System.Exception ex){Destroy(instance);Status="Zombie-Netzwerkspawn fehlgeschlagen: "+ex.Message;Debug.LogException(ex,this);return false;}
            if(!networkObject.IsSpawned){if(instance)Destroy(instance);return false;}
            record.agent=agent;active.Add(record);return true;
        }
        static int Seed(int world,int a,int b,int c)
            =>unchecked(world*397^a*73856093^b*19349663^c*83492791);
        void Add(Candidate c)
        {
            float d=Nearest(c.center);
            var shot=LatestShot(c.center);
            if((d>viewRadius+ActivationBuffer+10f&&shot==null)||!candidateKeys.Add(c.key))return;
            c.score=Mathf.Min(d,shot!=null?Distance(shot.origin,c.center):float.PositiveInfinity)-(c.house?30f:0f);candidates.Add(c);
        }
        void BuildCandidates(WorldStreamer stream)
        {
            houses.Clear();stream.CollectBuildings(houses);candidates.Clear();candidateKeys.Clear();outdoorCells.Clear();
            int worldSeed=stream.world.seed;
            foreach(var house in houses)
            {
                if(!house||(Nearest(house.transform.position)>viewRadius+ActivationBuffer+10f&&LatestShot(house.transform.position)==null))continue;
                var p=house.transform.position;int x=Mathf.RoundToInt(p.x*10),z=Mathf.RoundToInt(p.z*10);
                var rng=new System.Random(Seed(worldSeed,x,z,1));
                if(rng.NextDouble()<.12)continue; // a few buildings stay empty
                int count=rng.Next(1,house.footprint.x*house.footprint.y>=90?5:4);
                for(int i=0;i<count;i++)Add(new Candidate{key=$"H:{x}:{z}:{i}",center=p,house=house,seed=Seed(worldSeed,x,z,i+100),slot=i});
            }
            foreach(var player in players)AddOutdoor(player,viewRadius+ActivationBuffer);
            foreach(var shot in gunshots)AddOutdoor(shot.origin,gunshotRadius);
            candidates.Sort((a,b)=>{int score=a.score.CompareTo(b.score);return score!=0?score:string.CompareOrdinal(a.key,b.key);});

            void AddOutdoor(Vector3 center,float radius)
            {
                int minX=Mathf.FloorToInt((center.x-radius)/Grid),maxX=Mathf.FloorToInt((center.x+radius)/Grid),
                    minZ=Mathf.FloorToInt((center.z-radius)/Grid),maxZ=Mathf.FloorToInt((center.z+radius)/Grid);
                for(int z=minZ;z<=maxZ;z++)for(int x=minX;x<=maxX;x++)
                {
                    int seed=Seed(worldSeed,x,z,11);var rng=new System.Random(seed);
                    var pos=new Vector3((x+.15f+.7f*(float)rng.NextDouble())*Grid,0,(z+.15f+.7f*(float)rng.NextDouble())*Grid);
                    if(Mathf.Abs(pos.x)>WorldDefinition.Half-2||Mathf.Abs(pos.z)>WorldDefinition.Half-2||Distance(center,pos)>radius+10f)continue;
                    if(!outdoorCells.Add(new Vector2Int(x,z)))continue;
                    bool urban=UrbanLayout.IsUrban(pos.x,pos.z,15f);
                    if(rng.NextDouble()>(urban?.52:.16))continue;
                    if(InsideAnyBuilding(pos))continue;
                    Add(new Candidate{key=$"O:{x}:{z}",center=pos,seed=seed});
                }
            }
        }
        bool InsideAnyBuilding(Vector3 p)
        {
            foreach(var house in houses)
            {
                if(!house)continue;
                var local=house.transform.InverseTransformPoint(new Vector3(p.x,house.transform.position.y,p.z));
                if(Mathf.Abs(local.x)<house.footprint.x*.5f+.5f&&Mathf.Abs(local.z)<house.footprint.y*.5f+.5f)return true;
            }
            return false;
        }
        bool Occupied(Vector3 p)
        {
            foreach(var record in active)
                if(record.agent&&!record.agent.Dead&&Distance(record.agent.transform.position,p)<1.4f)return true;
            // Keep a standing capsule clear of walls, furniture, vehicles, and other characters.
            return Physics.CheckCapsule(p+Vector3.up*.39f,p+Vector3.up*1.42f,.30f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
        }
        bool FindPosition(WorldStreamer stream,Candidate candidate,System.Random rng,out Vector3 result)
        {
            int attempts=candidate.house?16:1;
            for(int i=0;i<attempts;i++)
            {
                Vector3 p=candidate.center;
                if(candidate.house)
                {
                    var size=candidate.house.footprint;
                    var dx=((float)rng.NextDouble()-.5f)*Mathf.Max(0,size.x-1.6f);
                    var dz=((float)rng.NextDouble()-.5f)*Mathf.Max(0,size.y-1.6f);
                    p=candidate.house.transform.TransformPoint(new Vector3(dx,0,dz));
                }
                if(Nearest(p)<minSpawnDistance||!Eligible(p))continue;
                if(!TryGround(stream,p,candidate.house,out var ground)||Occupied(ground))continue;
                result=ground;return true;
            }
            result=default;return false;
        }
        bool TryGround(WorldStreamer stream,Vector3 p,RoofVisibility house,out Vector3 ground)
        {
            ground=default;
            var world=stream.world;var cell=WorldDefinition.Cell(p);
            if(world.HasLake(cell)&&Distance(p,WorldDefinition.Origin(cell)+new Vector3(250,0,250))<115f)return false;
            if(!stream.IsLoaded(cell)){stream.EnsureCell(p);Physics.SyncTransforms();}
            float reference=house?house.transform.position.y:world.Height(p.x,p.z);
            // Interior ray starts below the roof. Only real ground-level floors are valid,
            // not shelves, beds, counters or roofs.
            var origin=new Vector3(p.x,reference+(house?1.25f:2.5f),p.z);
            if(!Physics.Raycast(origin,Vector3.down,out var hit,house?1.85f:5f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))return false;
            if(hit.normal.y<.72f)return false;
            if(house)
            {
                if(!hit.collider.transform.IsChildOf(house.transform)||Mathf.Abs(hit.point.y-reference)>.32f)return false;
            }
            else if(!(hit.collider is TerrainCollider))return false;
            ground=hit.point+Vector3.up*.08f;return true;
        }
    }
}
