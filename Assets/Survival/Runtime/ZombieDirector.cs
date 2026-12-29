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
        [Range(1,16)] public int populationPerPlayer=16;
        [Range(1,28)] public int populationMaximum=28;
        public float minSpawnDistance=7f;
        [Header("Gunshot attraction")]
        [Range(25,100)] public float gunshotRadius=100f;
        [Range(1,32)] public int gunshotPopulationMaximum=32;
        const int GunshotPerPlayer=22;
        const float Grid=22f,Tick=.60f,ActivationBuffer=6f,RetireBuffer=15f,GunshotActivationSeconds=16f;
        const int SpawnBudget=3,MaxGunshotEvents=4;
        [Header("Lightweight zombie waves")]
        [Range(32,144)] public int hordePerPlayer=120;
        const int HordeGlobalMaximum=180;
        ZombieHorde horde;
        public float GunshotRadius=>gunshotRadius;
        public int CrowdCount=>horde?.Count??0;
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
            public int deathClip=-1,heardShot,hordeId;
            public ZombieAgent agent;
        }
        sealed class Gunshot {public Vector3 origin;public int sequence;public float expiry,reportedAt;}
        readonly List<Gunshot> gunshots=new();
        readonly List<Record> corpses=new();
        int shotSequence;
        public void ReportGunshot(Vector3 origin)
        {
            if(!registered||!manager||!manager.IsServer||!manager.IsListening)return;
            // Do not repeatedly reset an entire horde on each round in a burst.
            for(int i=gunshots.Count-1;i>=0;i--)
            {
                var old=gunshots[i];if(Distance(old.origin,origin)>=5f)continue;
                if(Distance(old.origin,origin)<2f&&Time.time-old.reportedAt<.35f)
                {old.expiry=Time.time+GunshotActivationSeconds;return;}
                gunshots.RemoveAt(i);
            }
            if(gunshots.Count>=MaxGunshotEvents)gunshots.RemoveAt(0);
            var shot=new Gunshot{origin=origin,sequence=++shotSequence,reportedAt=Time.time,expiry=Time.time+GunshotActivationSeconds};
            gunshots.Add(shot);
            horde?.OnShot(origin,shot.sequence,Mathf.Min(HordeGlobalMaximum,Mathf.Max(1,players.Count)*Mathf.Clamp(hordePerPlayer,32,144)));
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

        void Awake()
        {
            Instance=this;horde=new ZombieHorde(this);
            // Existing local scenes serialize the previous 250 m / 192-agent values.
            // Clamp those too, not just the defaults for newly created directors.
            gunshotRadius=Mathf.Clamp(gunshotRadius,25,100);
            populationPerPlayer=Mathf.Clamp(populationPerPlayer,1,16);
            populationMaximum=Mathf.Clamp(populationMaximum,1,28);
            gunshotPopulationMaximum=Mathf.Clamp(gunshotPopulationMaximum,1,32);
        }
        void OnDestroy(){horde?.Dispose();if(Instance==this){ZombieAgent.ClearCorpseMeshes();Instance=null;}}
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
            try
            {
                // Unity's default prefabs list may already contain the generated local Zombie.
                // Register only when neither the processed runtime list nor a configured list has it.
                var prefabs=manager.NetworkConfig.Prefabs;
                bool known=prefabs.Contains(zombiePrefab);
                if(!known&&prefabs.NetworkPrefabsLists!=null)
                    foreach(var list in prefabs.NetworkPrefabsLists)
                        if(list&&list.Contains(zombiePrefab)){known=true;break;}
                if(!known)
                {
                    if(manager.IsListening){Status="Zombie-Registrierung zu spät – Spiel neu starten";return;}
                    manager.AddNetworkPrefab(zombiePrefab);
                    if(!prefabs.Contains(zombiePrefab)){Status="Zombie-Registrierung fehlgeschlagen: Prefab nicht übernommen";Debug.LogError(Status,this);return;}
                }
            }
            catch(System.Exception e){Status="Zombie-Registrierung fehlgeschlagen: "+e.Message;Debug.LogException(e,this);return;}
            registered=true;Status="Bereit";
            Debug.Log("ZombieDirector: Prefab registriert; Sicht-/Netzwerkradius "+viewRadius+" m.",this);
        }
        static float Distance(Vector3 a,Vector3 b)=>ZombieAgent.Flat(a-b).magnitude;
        float Nearest(Vector3 p)
        {
            float result=float.PositiveInfinity;foreach(var player in players)result=Mathf.Min(result,Distance(player,p));return result;
        }
        public float NearestLivingPlayer(Vector3 position)=>Nearest(position);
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
            if(!obj||!obj.IsSpawned)return;
            foreach(var client in manager.ConnectedClientsList)
            {
                if(client.ClientId==NetworkManager.ServerClientId)continue;
                try
                {
                    bool visible=PlayerInRange(client.ClientId,agent.transform.position);
                    bool observed=obj.IsNetworkVisibleTo(client.ClientId);
                    if(visible&&!observed)obj.NetworkShow(client.ClientId);
                    else if(!visible&&observed)obj.NetworkHide(client.ClientId);
                }
                catch(System.Exception e){ReportNetworkError("Observer",e);}
            }
        }
        float networkErrorLogAt;
        void ReportNetworkError(string operation,System.Exception e)
        {
            if(Time.unscaledTime<networkErrorLogAt)return;
            networkErrorLogAt=Time.unscaledTime+5f;
            Debug.LogWarning("ZombieDirector "+operation+": "+e,this);
        }
        void Update()
        {
            if(!registered||!manager)return;
            if(!manager.IsListening)
            {
                if(wasListening){records.Clear();active.Clear();corpses.Clear();gunshots.Clear();shotSequence=0;retryAfter.Clear();horde?.Reset();ZombieAgent.ClearCorpseMeshes();wasListening=false;LocalCount=0;Status="Bereit";}
                return;
            }
            wasListening=true;
            if(manager.IsServer&&horde!=null&&horde.Step())PublishHorde();
            if(Time.unscaledTime<nextTick)return;nextTick=Time.unscaledTime+Tick;
            var local=manager.LocalClient?.PlayerObject;
            LocalCount=0;
            if(local)
                foreach(var agent in FindObjectsByType<ZombieAgent>(FindObjectsSortMode.None))
                    if(agent.IsSpawned&&!agent.Dead&&Distance(local.transform.position,agent.transform.position)<=viewRadius)LocalCount++;
            if(local&&horde!=null)LocalCount+=horde.CountVisible(local.transform.position);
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
                {
                    if(record.hordeId>0&&!record.dead)horde?.Demote(record.hordeId,record.anchor,0,record.health);
                    record.agent=null;active.RemoveAt(i);continue;
                }
                if(agent.Dead&&!record.dead)
                {
                    record.dead=true;record.health=0;
                    record.corpsePosition=agent.transform.position;record.corpseRotation=agent.transform.rotation;
                    record.deathClip=agent.Pose.Value;
                    if(!agent.Lost)corpses.Add(record);
                    if(record.hordeId>0)horde?.MarkDead(record.hordeId);
                }
                float distance=Nearest(agent.transform.position);
                bool distant=distance>viewRadius+RetireBuffer;
                bool keepInvestigator=!agent.Dead&&agent.InvestigatingGunshot&&distance<=gunshotRadius+RetireBuffer+30f;
                bool demote=record.hordeId>0&&!agent.Dead&&distance>34f;
                if(agent.Lost||demote||!stream.IsLoaded(WorldDefinition.Cell(agent.transform.position))||(distant&&!keepInvestigator))
                {
                    record.health=agent.Health.Value;record.runner=agent.Runner.Value;
                    Vector3 lastPosition=agent.transform.position;float lastYaw=agent.transform.eulerAngles.y;
                    var obj=agent.NetworkObject;
                    if(obj&&obj.IsSpawned)
                    {
                        try{obj.Despawn(true);}catch(System.Exception e){ReportNetworkError("Despawn",e);}
                        if(obj&&obj.IsSpawned)continue;
                    }
                    if(record.hordeId>0&&!record.dead)horde?.Demote(record.hordeId,lastPosition,lastYaw,record.health);
                    record.agent=null;active.RemoveAt(i);continue;
                }
                if(!agent.Dead){living++;Notify(record,LatestShot(agent.transform.position));}
                RefreshObservers(agent);
            }
            if(players.Count==0){Status="Warte auf lebende Spieler";return;}

            // Stream the exact death location and frozen pose back in if the player returns.
            // No timed corpse removal, and killed slots never generate living zombies again this session.
            int spawnAttempts=0;
            foreach(var record in corpses)
            {
                if(record.agent||Nearest(record.corpsePosition)>viewRadius+ActivationBuffer)continue;
                if(spawnAttempts>=1)break;
                // Terrain streaming belongs to the player, not to zombie activation.
                if(!stream.IsLoaded(WorldDefinition.Cell(record.corpsePosition)))continue;
                spawnAttempts++;
                if(!SpawnRecord(record,record.corpsePosition,record.corpseRotation)&&!registered)return;
            }

            int normalCap=Mathf.Min(populationMaximum,players.Count*populationPerPlayer);
            int attractionCap=Mathf.Max(normalCap,Mathf.Min(gunshotPopulationMaximum,players.Count*GunshotPerPlayer));
            if(CrowdCount>0)
            {
                // Prioritise approaching wave members over spawning additional individual wanderers.
                normalCap=Mathf.Min(normalCap,players.Count*10);
                while(living<attractionCap&&spawnAttempts<SpawnBudget)
                {
                    var member=horde.PromotionCandidate();if(member==null)break;
                    spawnAttempts++;
                    var record=new Record{anchor=member.position,health=member.health,runner=member.runner,hordeId=member.id};
                    if(!SpawnRecord(record,member.position,Quaternion.Euler(0,member.yaw,0)))break;
                    horde.MarkPromoted(member);
                    record.agent.HearGunshot(member.group.goal,member.group.shot);
                    record.heardShot=member.group.shot;living++;
                }
            }
            houses.Clear();stream.CollectBuildings(houses);
            blocked=0;
            // Do not repeatedly rebuild the candidate grid or sync all physics transforms when full.
            if(living>=attractionCap||(living>=normalCap&&gunshots.Count==0))
            {
                Status=$"Aktiv {living}/{(gunshots.Count>0||living>normalCap?attractionCap:normalCap)} · Horde {CrowdCount} · Leichen {corpses.Count}";
                return;
            }
            BuildCandidates(stream);Physics.SyncTransforms();
            foreach(var candidate in candidates)
            {
                if(spawnAttempts>=SpawnBudget||living>=attractionCap)break;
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
                spawnAttempts++;
                if(!SpawnRecord(record,position,Quaternion.Euler(0,(float)rng.NextDouble()*360f,0)))
                {
                    if(!registered)return;
                    blocked++;retryAfter[candidate.key]=Time.time+3f;continue;
                }
                retryAfter.Remove(candidate.key);Notify(record,shot);living++;
            }
            Status=$"Aktiv {living}/{(gunshots.Count>0||living>normalCap?attractionCap:normalCap)} · Horde {CrowdCount} · Leichen {corpses.Count} · blockiert {blocked}";
        }
        bool SpawnRecord(Record record,Vector3 position,Quaternion rotation)
        {
            GameObject instance=null;NetworkObject networkObject=null;
            try
            {
                instance=Instantiate(zombiePrefab,position,rotation);
                var agent=instance.GetComponent<ZombieAgent>();
                networkObject=instance.GetComponent<NetworkObject>();
                if(!agent||!networkObject||!agent.motion||!agent.motion.Ready)
                {Destroy(instance);Status="Zombie-Animationen fehlen oder sind ungültig – Setup erneut ausführen";Debug.LogError(Status,this);registered=false;return false;}
                agent.ConfigurePopulation(record.health,record.runner,record.deathClip);
                networkObject.CheckObjectVisibility=id=>instance&&PlayerInRange(id,instance.transform.position);
                networkObject.Spawn(true);
                if(!networkObject||!networkObject.IsSpawned){if(instance)Destroy(instance);return false;}
                record.agent=agent;if(record.dead&&record.deathClip<0)record.deathClip=agent.Pose.Value;active.Add(record);return true;
            }
            catch(System.Exception e)
            {
                // Do not destroy a still-spawned NetworkObject behind Netcode's back.
                if(networkObject&&networkObject.IsSpawned)
                {
                    try{networkObject.Despawn(true);}catch(System.Exception cleanup){ReportNetworkError("Spawn cleanup",cleanup);}
                }
                if(instance&&networkObject&&networkObject.IsSpawned)
                {
                    // A partially successful spawn is still owned by Netcode. Track it
                    // so the normal update/retirement path can clean it up safely.
                    var survivor=instance.GetComponent<ZombieAgent>();
                    if(survivor){record.agent=survivor;active.Add(record);ReportNetworkError("Spawn",e);return true;}
                }
                if(instance&&(!networkObject||!networkObject.IsSpawned))Destroy(instance);
                ReportNetworkError("Spawn",e);return false;
            }
        }
        // Lightweight crowd API. Only the authoritative host creates and damages members.
        public bool TryCrowdGround(Vector3 p,out Vector3 ground)
        {
            ground=default;var stream=WorldStreamer.Instance;
            if(!stream||!stream.world)return false;
            p=WorldDefinition.Clamp(p);var cell=WorldDefinition.Cell(p);
            if(stream.world.HasLake(cell)&&Distance(p,WorldDefinition.Origin(cell)+new Vector3(250,0,250))<115f)return false;
            if(InsideAnyBuilding(p)||!stream.TryCrowdHeight(p,out float height))return false;
            ground=new Vector3(p.x,height+.06f,p.z);return true;
        }
        public bool CanPromoteCrowd(Vector3 p)=>!Occupied(p);
        public bool TryHitCrowd(Vector3 start,Vector3 direction,float limit,float damage,out float distance)
        {
            distance=limit;return manager&&manager.IsServer&&horde!=null&&horde.TryHit(start,direction,limit,damage,out distance);
        }
        public void AddCrowdCorpse(Vector3 position,Quaternion rotation,bool runner)
        {
            corpses.Add(new Record{anchor=position,corpsePosition=position,corpseRotation=rotation,health=0,dead=true,runner=runner});
        }
        public void ReceiveHorde(int[] ids,Vector3[] positions,float[] yaw,byte[] gait)=>horde?.Receive(ids,positions,yaw,gait);
        void PublishHorde()
        {
            var session=GameSession.Instance;
            if(!session||!session.IsSpawned||horde==null)return;
            foreach(var client in manager.ConnectedClientsList)
            {
                if(!client.PlayerObject)continue;
                horde.Snapshot(client.PlayerObject.transform.position,out var ids,out var positions,out var yaw,out var gait);
                if(client.ClientId==NetworkManager.ServerClientId)
                    ReceiveHorde(ids,positions,yaw,gait);
                else
                {
                    try{session.SendHordeSnapshot(client.ClientId,ids,positions,yaw,gait);}
                    catch(System.Exception e){ReportNetworkError("Horde snapshot",e);}
                }
            }
        }
        void LateUpdate()
        {
            if(!registered||!manager||!manager.IsListening||!manager.IsClient||horde==null)return;
            var local=manager.LocalClient?.PlayerObject;
            if(local)horde.Draw(local.transform.position);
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
            candidates.Clear();candidateKeys.Clear();outdoorCells.Clear();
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
            if(!stream.IsLoaded(cell))return false;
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
